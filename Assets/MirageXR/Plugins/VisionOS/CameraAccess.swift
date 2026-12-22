import ARKit
import AVFoundation
import Foundation
import SwiftUI
import UnityFramework
import RealityKit
import MetalKit
import Accelerate

// MARK: - Shared state
//
// All mutable state below is accessed both from the Unity main thread (via the
// @_cdecl entry points) and from the Swift concurrency thread pool (capture task).
// Every access MUST be guarded by `stateLock`.

private let stateLock = NSLock()
private let mtlDevice: MTLDevice = MTLCreateSystemDefaultDevice()!
private var textureCache: CVMetalTextureCache? = nil
private var commandQueue: MTLCommandQueue? = nil

/// Capture states reported to Unity via `getCaptureState()`.
private enum CaptureState: Int32 {
    case idle = 0
    case starting = 1
    case running = 2
    case failed = 3
}

private var captureState: CaptureState = .idle
private var arKitSession: ARKitSession? = nil
private var captureTask: Task<Void, Never>? = nil
private var eventsTask: Task<Void, Never>? = nil
/// Incremented on every start/stop. A capture task only publishes frames while
/// its generation is still the current one, so stale tasks can never overwrite state.
private var sessionGeneration: Int = 0
private var authorizationGranted: Bool = false

/// Ring buffer of textures. The writer never writes into the texture that is
/// currently published (`latestIndex`) or currently acquired by Unity (`lockedIndex`).
private let ringSize = 3
private var ringTextures: [MTLTexture?] = [nil, nil, nil]
private var latestIndex: Int = -1
private var lockedIndex: Int = -1
private var currentFrameId: Int64 = 0
private var textureWidth: Int = 1920
private var textureHeight: Int = 1080

public typealias NativePermissionCallback = @convention(c) (Bool) -> Void
public typealias NativeVideoRecordingCallback = @convention(c) (Bool, UnsafePointer<CChar>?) -> Void

// MARK: - Video recording state (AVAssetWriter + optional AVAudioEngine mic)

private let recordingQueue = DispatchQueue(label: "com.wekit.miragexr.visionos.videorecording")
private var isRecordingVideo: Bool = false
private var recordingOutputUrl: URL? = nil
private var assetWriter: AVAssetWriter? = nil
private var videoWriterInput: AVAssetWriterInput? = nil
private var audioWriterInput: AVAssetWriterInput? = nil
private var recordingSessionStarted: Bool = false
private var recordingStartTimestamp: CMTime = .invalid
private var audioEngine: AVAudioEngine? = nil
private var recordingStartedCapture: Bool = false
private var recordingAudioSampleIndex: Int64 = 0
private var recordingAudioFormat: AVAudioFormat? = nil

// MARK: - Permissions

@_cdecl("VisionOS_IsCameraPermissionGranted")
public func visionOS_IsCameraPermissionGranted() -> Bool {
    let semaphore = DispatchSemaphore(value: 0)
    var granted = false
    Task {
        let session = ARKitSession()
        let status = await session.queryAuthorization(for: [.cameraAccess])
        granted = (status[.cameraAccess] == .allowed)
        semaphore.signal()
    }
    _ = semaphore.wait(timeout: .now() + 1.0)
    if granted {
        stateLock.lock()
        authorizationGranted = true
        stateLock.unlock()
    }
    return granted
}

@_cdecl("VisionOS_RequestCameraPermission")
public func visionOS_RequestCameraPermission(_ callback: @escaping NativePermissionCallback) {
    Task {
        let session = ARKitSession()
        let status = await session.requestAuthorization(for: [.cameraAccess])
        let granted = (status[.cameraAccess] == .allowed)
        stateLock.lock()
        authorizationGranted = granted
        stateLock.unlock()
        callback(granted)
    }
}

// MARK: - Session lifecycle

/// Creates the ARKitSession object if needed. Does not start any data provider.
@_cdecl("prepareCapture")
public func prepareCapture() {
    stateLock.lock()
    if arKitSession == nil {
        arKitSession = ARKitSession()
    }
    stateLock.unlock()
}

/// Starts streaming camera frames. Idempotent: if a stream is already starting or
/// running, this call does nothing. If a previous stream is still shutting down,
/// the new stream waits for it to finish before running a new CameraFrameProvider.
@_cdecl("startCapture")
public func startCapture() {
    stateLock.lock()
    if captureState == .starting || captureState == .running {
        stateLock.unlock()
        return
    }

    if arKitSession == nil {
        arKitSession = ARKitSession()
    }
    let session = arKitSession!
    sessionGeneration += 1
    let generation = sessionGeneration
    let previousTask = captureTask
    let alreadyAuthorized = authorizationGranted
    captureState = .starting
    stateLock.unlock()

    print("[CameraAccess] Starting capture (generation \(generation))")

    eventsTask = Task {
        for await event in session.events {
            switch event {
            case .authorizationChanged(let type, let status):
                print("[CameraAccess] Authorization changed: \(type) -> \(status)")
                if type == .cameraAccess && status != .allowed {
                    setFailed(generation: generation, reason: "camera access revoked")
                }
            case .dataProviderStateChanged(_, let newState, let error):
                print("[CameraAccess] Data provider state: \(newState) error: \(String(describing: error))")
                if error != nil {
                    setFailed(generation: generation, reason: "data provider error")
                }
            default:
                break
            }
        }
    }

    let task = Task {
        // Make sure the previous provider/session is completely shut down before
        // running a new CameraFrameProvider (only one can be active at a time).
        if let previousTask = previousTask {
            await previousTask.value
        }
        guard isCurrent(generation), !Task.isCancelled else { return }

        if !alreadyAuthorized {
            let authResult = await session.requestAuthorization(for: [.cameraAccess])
            guard authResult[.cameraAccess] == .allowed else {
                print("[CameraAccess] Camera access not allowed: \(authResult)")
                setFailed(generation: generation, reason: "not authorized")
                return
            }
            stateLock.lock()
            authorizationGranted = true
            stateLock.unlock()
        }

        let formats = CameraVideoFormat.supportedVideoFormats(for: .main, cameraPositions: [.left])
        guard let videoFormat = formats.first else {
            print("[CameraAccess] No supported video format found")
            setFailed(generation: generation, reason: "no video format")
            return
        }

        // Running a new provider immediately after a previous one stopped can fail
        // transiently, so retry a few times.
        var cameraFrameProvider: CameraFrameProvider? = nil
        for attempt in 1...3 {
            guard isCurrent(generation), !Task.isCancelled else { return }
            let provider = CameraFrameProvider()
            do {
                try await session.run([provider])
                cameraFrameProvider = provider
                break
            } catch {
                print("[CameraAccess] ARKitSession.run failed (attempt \(attempt)): \(error)")
                try? await Task.sleep(nanoseconds: 300_000_000)
            }
        }

        guard let provider = cameraFrameProvider else {
            setFailed(generation: generation, reason: "session run failed")
            return
        }

        guard let frameUpdates = provider.cameraFrameUpdates(for: videoFormat) else {
            print("[CameraAccess] cameraFrameUpdates returned nil")
            setFailed(generation: generation, reason: "no frame updates")
            return
        }

        stateLock.lock()
        if sessionGeneration == generation {
            captureState = .running
        }
        stateLock.unlock()
        print("[CameraAccess] ARKit camera stream running (generation \(generation))")

        for await cameraFrameUpdate in frameUpdates {
            guard isCurrent(generation), !Task.isCancelled else { break }
            let sample = cameraFrameUpdate.primarySample
            appendRecordedVideoFrame(pixelBuffer: sample.pixelBuffer, timestamp: sample.parameters.captureTimestamp)
            processFrame(sample.pixelBuffer, generation: generation)
        }
        print("[CameraAccess] Frame update loop finished (generation \(generation))")
    }

    stateLock.lock()
    // Only store if nothing else started/stopped in the meantime.
    if sessionGeneration == generation {
        captureTask = task
    } else {
        task.cancel()
    }
    stateLock.unlock()
}

/// Stops streaming and frees the ARKitSession and all textures.
@_cdecl("stopCapture")
public func stopCapture() {
    stateLock.lock()
    sessionGeneration += 1
    let session = arKitSession
    arKitSession = nil
    let task = captureTask
    // Keep a reference so a subsequent start can await full shutdown.
    // The task itself is cancelled below.
    let evTask = eventsTask
    eventsTask = nil
    captureState = .idle
    ringTextures = Array(repeating: nil, count: ringSize)
    latestIndex = -1
    lockedIndex = -1
    if let cache = textureCache {
        CVMetalTextureCacheFlush(cache, 0)
    }
    stateLock.unlock()

    print("[CameraAccess] Stopping capture")
    task?.cancel()
    evTask?.cancel()
    session?.stop()
}

// MARK: - Frame access for Unity

@_cdecl("getCaptureState")
public func getCaptureState() -> Int32 {
    stateLock.lock()
    defer { stateLock.unlock() }
    return captureState.rawValue
}

@_cdecl("getFrameId")
public func getFrameId() -> Int64 {
    stateLock.lock()
    defer { stateLock.unlock() }
    return currentFrameId
}

@_cdecl("getTextureWidth")
public func getTextureWidth() -> Int32 {
    stateLock.lock()
    defer { stateLock.unlock() }
    return Int32(textureWidth)
}

@_cdecl("getTextureHeight")
public func getTextureHeight() -> Int32 {
    stateLock.lock()
    defer { stateLock.unlock() }
    return Int32(textureHeight)
}

/// Returns the latest complete frame (or nil) without locking it. Prefer
/// `acquireLatestTexture` / `releaseTexture` for safe reads.
@_cdecl("getTexture")
public func getTexture() -> UnsafeMutableRawPointer? {
    stateLock.lock()
    defer { stateLock.unlock() }
    guard latestIndex >= 0, let tex = ringTextures[latestIndex] else { return nil }
    return Unmanaged.passUnretained(tex).toOpaque()
}

/// Locks the latest complete frame so the capture thread will not write into it
/// until `releaseTexture()` is called. Returns a consistent snapshot of frame id
/// and dimensions together with the texture pointer.
@_cdecl("acquireLatestTexture")
public func acquireLatestTexture(_ outFrameId: UnsafeMutablePointer<Int64>,
                                 _ outWidth: UnsafeMutablePointer<Int32>,
                                 _ outHeight: UnsafeMutablePointer<Int32>) -> UnsafeMutableRawPointer? {
    stateLock.lock()
    defer { stateLock.unlock() }
    guard latestIndex >= 0, let tex = ringTextures[latestIndex] else {
        outFrameId.pointee = currentFrameId
        outWidth.pointee = 0
        outHeight.pointee = 0
        return nil
    }
    lockedIndex = latestIndex
    outFrameId.pointee = currentFrameId
    outWidth.pointee = Int32(tex.width)
    outHeight.pointee = Int32(tex.height)
    return Unmanaged.passUnretained(tex).toOpaque()
}

@_cdecl("releaseTexture")
public func releaseTexture() {
    stateLock.lock()
    lockedIndex = -1
    stateLock.unlock()
}

// MARK: - Video recording (AVAssetWriter H.264 + AAC)

@_cdecl("startVideoRecording")
public func startVideoRecording(_ outputPathPtr: UnsafePointer<CChar>?) -> Int32 {
    guard let outputPathPtr = outputPathPtr else {
        print("[CameraAccess] startVideoRecording called with nil path")
        return 0
    }
    let outputPath = String(cString: outputPathPtr)
    guard !outputPath.isEmpty else {
        return 0
    }

    var shouldStartCapture = false
    var alreadyRecording = false
    stateLock.lock()
    if isRecordingVideo {
        alreadyRecording = true
    } else {
        let outputUrl = URL(fileURLWithPath: outputPath)
        let dirUrl = outputUrl.deletingLastPathComponent()
        try? FileManager.default.createDirectory(at: dirUrl, withIntermediateDirectories: true)
        if FileManager.default.fileExists(atPath: outputPath) {
            try? FileManager.default.removeItem(at: outputUrl)
        }
        recordingOutputUrl = outputUrl
        isRecordingVideo = true
        recordingSessionStarted = false
        recordingStartTimestamp = .invalid
        recordingAudioSampleIndex = 0
        recordingStartedCapture = (captureState == .idle || captureState == .failed)
        shouldStartCapture = recordingStartedCapture
    }
    stateLock.unlock()

    if alreadyRecording {
        print("[CameraAccess] Video recording is already active")
        return 0
    }

    if shouldStartCapture {
        prepareCapture()
        startCapture()
    }

    recordingQueue.async {
        setupAudioRecordingIfAuthorized()
    }

    print("[CameraAccess] Video recording armed -> \(outputPath)")
    return 1
}

@_cdecl("stopVideoRecording")
public func stopVideoRecording(_ callback: @escaping NativeVideoRecordingCallback) {
    stateLock.lock()
    guard isRecordingVideo else {
        stateLock.unlock()
        callback(false, nil)
        return
    }
    isRecordingVideo = false
    let shouldStopCapture = recordingStartedCapture
    recordingStartedCapture = false
    let outputUrl = recordingOutputUrl
    stateLock.unlock()

    recordingQueue.async {
        stopAudioEngineInternal()

        guard let writer = assetWriter, let outputUrl = outputUrl else {
            resetWriterStateInternal()
            if shouldStopCapture {
                stopCapture()
            }
            callback(false, nil)
            return
        }

        videoWriterInput?.markAsFinished()
        audioWriterInput?.markAsFinished()

        if writer.status == .writing {
            writer.finishWriting {
                let success = (writer.status == .completed) && FileManager.default.fileExists(atPath: outputUrl.path)
                if !success {
                    print("[CameraAccess] AVAssetWriter failed: \(String(describing: writer.error))")
                }
                recordingQueue.async {
                    resetWriterStateInternal()
                    if shouldStopCapture {
                        stopCapture()
                    }
                    if success {
                        outputUrl.path.withCString { cStr in
                            callback(true, cStr)
                        }
                    } else {
                        callback(false, nil)
                    }
                }
            }
        } else {
            print("[CameraAccess] AVAssetWriter not in writing state (\(writer.status.rawValue)): \(String(describing: writer.error))")
            resetWriterStateInternal()
            if shouldStopCapture {
                stopCapture()
            }
            callback(false, nil)
        }
    }
}

@_cdecl("cancelVideoRecording")
public func cancelVideoRecording() {
    stateLock.lock()
    let wasRecording = isRecordingVideo
    isRecordingVideo = false
    let shouldStopCapture = recordingStartedCapture
    recordingStartedCapture = false
    let outputUrl = recordingOutputUrl
    stateLock.unlock()

    guard wasRecording || outputUrl != nil else { return }

    recordingQueue.async {
        stopAudioEngineInternal()
        if let writer = assetWriter, writer.status == .writing {
            writer.cancelWriting()
        }
        if let url = outputUrl {
            try? FileManager.default.removeItem(at: url)
        }
        resetWriterStateInternal()
        if shouldStopCapture {
            stopCapture()
        }
    }
}

private func ensureAssetWriterConfigured(width: Int, height: Int, sourceTime: CMTime) -> Bool {
    guard assetWriter == nil, let outputUrl = recordingOutputUrl else {
        return assetWriter != nil
    }

    do {
        let writer = try AVAssetWriter(outputURL: outputUrl, fileType: .mp4)
        let videoSettings: [String: Any] = [
            AVVideoCodecKey: AVVideoCodecType.h264,
            AVVideoWidthKey: width,
            AVVideoHeightKey: height,
            AVVideoCompressionPropertiesKey: [
                AVVideoAverageBitRateKey: max(2_000_000, width * height * 4),
                AVVideoProfileLevelKey: AVVideoProfileLevelH264HighAutoLevel,
            ],
        ]
        let vInput = AVAssetWriterInput(mediaType: .video, outputSettings: videoSettings)
        vInput.expectsMediaDataInRealTime = true
        guard writer.canAdd(vInput) else {
            print("[CameraAccess] Cannot add video writer input")
            return false
        }
        writer.add(vInput)
        videoWriterInput = vInput

        let audioSettings: [String: Any] = [
            AVFormatIDKey: kAudioFormatMPEG4AAC,
            AVSampleRateKey: 44100.0,
            AVNumberOfChannelsKey: 1,
            AVEncoderBitRateKey: 64000,
        ]
        let aInput = AVAssetWriterInput(mediaType: .audio, outputSettings: audioSettings)
        aInput.expectsMediaDataInRealTime = true
        if writer.canAdd(aInput) {
            writer.add(aInput)
            audioWriterInput = aInput
        }

        guard writer.startWriting() else {
            print("[CameraAccess] AVAssetWriter.startWriting failed: \(String(describing: writer.error))")
            return false
        }

        writer.startSession(atSourceTime: sourceTime)
        assetWriter = writer
        recordingSessionStarted = true
        recordingStartTimestamp = sourceTime
        return true
    } catch {
        print("[CameraAccess] Failed configuring AVAssetWriter: \(error)")
        return false
    }
}

private func appendRecordedVideoFrame(pixelBuffer: CVPixelBuffer, timestamp: TimeInterval) {
    stateLock.lock()
    let recording = isRecordingVideo
    stateLock.unlock()
    guard recording else { return }

    let width = CVPixelBufferGetWidth(pixelBuffer)
    let height = CVPixelBufferGetHeight(pixelBuffer)
    let presentationTime = CMTime(seconds: timestamp, preferredTimescale: 600)

    recordingQueue.async {
        stateLock.lock()
        let stillRecording = isRecordingVideo
        stateLock.unlock()
        guard stillRecording else { return }

        if !ensureAssetWriterConfigured(width: width, height: height, sourceTime: presentationTime) {
            return
        }
        guard let writer = assetWriter, writer.status == .writing,
              let vInput = videoWriterInput, vInput.isReadyForMoreMediaData else {
            return
        }

        var formatDesc: CMVideoFormatDescription?
        let descStatus = CMVideoFormatDescriptionCreateForImageBuffer(
            allocator: kCFAllocatorDefault,
            imageBuffer: pixelBuffer,
            formatDescriptionOut: &formatDesc)
        guard descStatus == noErr, let format = formatDesc else { return }

        var timing = CMSampleTimingInfo(
            duration: CMTime(value: 1, timescale: 30),
            presentationTimeStamp: presentationTime,
            decodeTimeStamp: .invalid)
        var sampleBuffer: CMSampleBuffer?
        let sbStatus = CMSampleBufferCreateReadyWithImageBuffer(
            allocator: kCFAllocatorDefault,
            imageBuffer: pixelBuffer,
            formatDescription: format,
            sampleTiming: &timing,
            sampleBufferOut: &sampleBuffer)
        if sbStatus == noErr, let sb = sampleBuffer {
            _ = vInput.append(sb)
        }
    }
}

private func setupAudioRecordingIfAuthorized() {
    let status = AVAudioApplication.shared.recordPermission
    guard status == .granted else {
        return
    }

    let engine = AVAudioEngine()
    let inputNode = engine.inputNode
    let format = inputNode.outputFormat(forBus: 0)
    guard format.sampleRate > 0, format.channelCount > 0 else {
        return
    }

    recordingAudioFormat = format
    inputNode.installTap(onBus: 0, bufferSize: 1024, format: format) { buffer, _ in
        appendRecordedAudioBuffer(buffer)
    }

    do {
        try engine.start()
        audioEngine = engine
    } catch {
        print("[CameraAccess] Failed starting AVAudioEngine for video recording: \(error)")
        inputNode.removeTap(onBus: 0)
    }
}

private func appendRecordedAudioBuffer(_ buffer: AVAudioPCMBuffer) {
    let frameLength = CMItemCount(buffer.frameLength)
    guard frameLength > 0 else { return }

    recordingQueue.async {
        stateLock.lock()
        let stillRecording = isRecordingVideo
        stateLock.unlock()
        guard stillRecording,
              recordingSessionStarted,
              recordingStartTimestamp.isValid,
              let writer = assetWriter, writer.status == .writing,
              let aInput = audioWriterInput, aInput.isReadyForMoreMediaData else {
            return
        }

        let format = buffer.format
        var sampleBuffer: CMSampleBuffer?
        var timing = CMSampleTimingInfo(
            duration: CMTime(value: 1, timescale: CMTimeScale(format.sampleRate)),
            presentationTimeStamp: CMTimeAdd(
                recordingStartTimestamp,
                CMTime(value: recordingAudioSampleIndex, timescale: CMTimeScale(format.sampleRate))),
            decodeTimeStamp: .invalid)
        recordingAudioSampleIndex += Int64(frameLength)

        let status = CMSampleBufferCreate(
            allocator: kCFAllocatorDefault,
            dataBuffer: nil,
            dataReady: false,
            makeDataReadyCallback: nil,
            refcon: nil,
            formatDescription: format.formatDescription,
            sampleCount: frameLength,
            sampleTimingEntryCount: 1,
            sampleTimingArray: &timing,
            sampleSizeEntryCount: 0,
            sampleSizeArray: nil,
            sampleBufferOut: &sampleBuffer)
        if status == noErr, let sb = sampleBuffer {
            if CMSampleBufferSetDataBufferFromAudioBufferList(
                sb,
                blockBufferAllocator: kCFAllocatorDefault,
                blockBufferMemoryAllocator: kCFAllocatorDefault,
                flags: 0,
                bufferList: buffer.audioBufferList) == noErr {
                _ = aInput.append(sb)
            }
        }
    }
}

private func stopAudioEngineInternal() {
    if let engine = audioEngine {
        engine.inputNode.removeTap(onBus: 0)
        engine.stop()
        audioEngine = nil
    }
    recordingAudioFormat = nil
}

private func resetWriterStateInternal() {
    assetWriter = nil
    videoWriterInput = nil
    audioWriterInput = nil
    recordingOutputUrl = nil
    recordingSessionStarted = false
    recordingStartTimestamp = .invalid
    recordingAudioSampleIndex = 0
}

// MARK: - Helpers

private func isCurrent(_ generation: Int) -> Bool {
    stateLock.lock()
    defer { stateLock.unlock() }
    return sessionGeneration == generation
}

private func setFailed(generation: Int, reason: String) {
    stateLock.lock()
    if sessionGeneration == generation {
        captureState = .failed
    }
    stateLock.unlock()
    print("[CameraAccess] Capture failed: \(reason)")
}

private func processFrame(_ pixelBuffer: CVPixelBuffer, generation: Int) {
    let pixelBufferBGRA: CVPixelBuffer
    do {
        guard let converted = try pixelBuffer.toBGRA() else { return }
        pixelBufferBGRA = converted
    } catch {
        print("[CameraAccess] Skipping frame, conversion failed: \(error)")
        return
    }

    let width = CVPixelBufferGetWidth(pixelBufferBGRA)
    let height = CVPixelBufferGetHeight(pixelBufferBGRA)

    stateLock.lock()
    if textureCache == nil {
        CVMetalTextureCacheCreate(kCFAllocatorDefault, nil, mtlDevice, nil, &textureCache)
    }
    let cacheRef = textureCache
    stateLock.unlock()
    guard let cache = cacheRef else { return }

    var cvTexture: CVMetalTexture?
    let status = CVMetalTextureCacheCreateTextureFromImage(kCFAllocatorDefault,
                                                           cache,
                                                           pixelBufferBGRA,
                                                           nil,
                                                           .bgra8Unorm_srgb,
                                                           width,
                                                           height,
                                                           0,
                                                           &cvTexture)
    guard status == kCVReturnSuccess,
          let imageTexture = cvTexture,
          let sourceTexture = CVMetalTextureGetTexture(imageTexture) else { return }

    // Pick a ring slot that is neither published nor locked by Unity.
    stateLock.lock()
    guard sessionGeneration == generation else {
        stateLock.unlock()
        return
    }
    var writeIndex = 0
    for i in 0..<ringSize where i != latestIndex && i != lockedIndex {
        writeIndex = i
        break
    }
    var target = ringTextures[writeIndex]
    if target == nil || target!.width != width || target!.height != height {
        let descriptor = MTLTextureDescriptor.texture2DDescriptor(pixelFormat: sourceTexture.pixelFormat,
                                                                  width: width,
                                                                  height: height,
                                                                  mipmapped: false)
        descriptor.usage = [.shaderRead]
        target = mtlDevice.makeTexture(descriptor: descriptor)
        ringTextures[writeIndex] = target
    }
    if commandQueue == nil {
        commandQueue = mtlDevice.makeCommandQueue()
    }
    let queue = commandQueue
    stateLock.unlock()

    guard let destination = target,
          let commandBuffer = queue?.makeCommandBuffer(),
          let blitEncoder = commandBuffer.makeBlitCommandEncoder() else { return }

    blitEncoder.copy(from: sourceTexture,
                     sourceSlice: 0, sourceLevel: 0,
                     sourceOrigin: MTLOrigin(x: 0, y: 0, z: 0),
                     sourceSize: MTLSizeMake(width, height, 1),
                     to: destination, destinationSlice: 0, destinationLevel: 0,
                     destinationOrigin: MTLOrigin(x: 0, y: 0, z: 0))
    blitEncoder.endEncoding()
    commandBuffer.commit()
    commandBuffer.waitUntilCompleted()

    // Publish the completed frame.
    stateLock.lock()
    if sessionGeneration == generation && ringTextures[writeIndex] === destination {
        latestIndex = writeIndex
        textureWidth = width
        textureHeight = height
        currentFrameId += 1
    }
    stateLock.unlock()
}

// MARK: - Pixel format conversion

enum CameraAccessError: Error {
    case conversionFailed(vImage_Error)
    case bufferUnavailable
}

extension CVPixelBuffer {
    public func toBGRA() throws -> CVPixelBuffer? {
        let pixelBuffer = self
        let pixelFormat = CVPixelBufferGetPixelFormatType(pixelBuffer)
        guard pixelFormat == kCVPixelFormatType_420YpCbCr8BiPlanarFullRange else { return pixelBuffer }

        CVPixelBufferLockBaseAddress(pixelBuffer, .readOnly)
        defer { CVPixelBufferUnlockBaseAddress(pixelBuffer, .readOnly) }

        guard let yImage = VImage(pixelBuffer: pixelBuffer, plane: 0),
              let cbcrImage = VImage(pixelBuffer: pixelBuffer, plane: 1),
              let outPixelBuffer = CVPixelBuffer.make(width: yImage.width, height: yImage.height, format: kCVPixelFormatType_32BGRA) else {
            throw CameraAccessError.bufferUnavailable
        }

        CVPixelBufferLockBaseAddress(outPixelBuffer, [])
        defer { CVPixelBufferUnlockBaseAddress(outPixelBuffer, []) }

        guard var argbImage = VImage(pixelBuffer: outPixelBuffer) else {
            throw CameraAccessError.bufferUnavailable
        }
        try argbImage.draw(yBuffer: yImage.buffer, cbcrBuffer: cbcrImage.buffer)
        argbImage.permute(channelMap: [3, 2, 1, 0])
        return outPixelBuffer
    }
}

struct VImage {
    let width: Int
    let height: Int
    let bytesPerRow: Int
    var buffer: vImage_Buffer
    init?(pixelBuffer: CVPixelBuffer, plane: Int) {
        guard let rawBuffer = CVPixelBufferGetBaseAddressOfPlane(pixelBuffer, plane) else { return nil }
        self.width = CVPixelBufferGetWidthOfPlane(pixelBuffer, plane)
        self.height = CVPixelBufferGetHeightOfPlane(pixelBuffer, plane)
        self.bytesPerRow = CVPixelBufferGetBytesPerRowOfPlane(pixelBuffer, plane)
        self.buffer = vImage_Buffer(
            data: UnsafeMutableRawPointer(mutating: rawBuffer),
            height: vImagePixelCount(height),
            width: vImagePixelCount(width),
            rowBytes: bytesPerRow)
    }
    init?(pixelBuffer: CVPixelBuffer) {
        guard let rawBuffer = CVPixelBufferGetBaseAddress(pixelBuffer) else { return nil }
        self.width = CVPixelBufferGetWidth(pixelBuffer)
        self.height = CVPixelBufferGetHeight(pixelBuffer)
        self.bytesPerRow = CVPixelBufferGetBytesPerRow(pixelBuffer)
        self.buffer = vImage_Buffer(
            data: UnsafeMutableRawPointer(mutating: rawBuffer),
            height: vImagePixelCount(height),
            width: vImagePixelCount(width),
            rowBytes: bytesPerRow)
    }
    mutating func draw(yBuffer: vImage_Buffer, cbcrBuffer: vImage_Buffer) throws {
        try buffer.draw(yBuffer: yBuffer, cbcrBuffer: cbcrBuffer)
    }
    mutating func permute(channelMap: [UInt8]) {
        buffer.permute(channelMap: channelMap)
    }
}

extension CVPixelBuffer {
    func with<T>(_ closure: ((_ pixelBuffer: CVPixelBuffer) -> T)) -> T {
        CVPixelBufferLockBaseAddress(self, .readOnly)
        let result = closure(self)
        CVPixelBufferUnlockBaseAddress(self, .readOnly)
        return result
    }
    static func make(width: Int, height: Int, format: OSType) -> CVPixelBuffer? {
        var pixelBuffer: CVPixelBuffer? = nil
        CVPixelBufferCreate(kCFAllocatorDefault,
                            width,
                            height,
                            format,
                            [String(kCVPixelBufferIOSurfacePropertiesKey): [
                                "IOSurfaceOpenGLESFBOCompatibility": true,
                                "IOSurfaceOpenGLESTextureCompatibility": true,
                                "IOSurfaceCoreAnimationCompatibility": true,
                            ]] as CFDictionary,
                            &pixelBuffer)
        return pixelBuffer
    }
}

/// Conversion matrix is constant, so generate it once.
private let ycbcrToARGBMatrix: vImage_YpCbCrToARGB = {
    var pixelRange = vImage_YpCbCrPixelRange(Yp_bias: 0, CbCr_bias: 128, YpRangeMax: 255, CbCrRangeMax: 255, YpMax: 255, YpMin: 1, CbCrMax: 255, CbCrMin: 0)
    var matrix = vImage_YpCbCrToARGB()
    vImageConvert_YpCbCrToARGB_GenerateConversion(kvImage_YpCbCrToARGBMatrix_ITU_R_709_2, &pixelRange, &matrix, kvImage420Yp8_CbCr8, kvImageARGB8888, UInt32(kvImageNoFlags))
    return matrix
}()

extension vImage_Buffer {
    mutating func draw(yBuffer: vImage_Buffer, cbcrBuffer: vImage_Buffer) throws {
        var yBuffer = yBuffer
        var cbcrBuffer = cbcrBuffer
        var conversionMatrix = ycbcrToARGBMatrix
        let error = vImageConvert_420Yp8_CbCr8ToARGB8888(&yBuffer, &cbcrBuffer, &self, &conversionMatrix, nil, 255, UInt32(kvImageNoFlags))
        if error != kvImageNoError {
            throw CameraAccessError.conversionFailed(error)
        }
    }
    mutating func permute(channelMap: [UInt8]) {
        vImagePermuteChannels_ARGB8888(&self, &self, channelMap, 0)
    }
}
