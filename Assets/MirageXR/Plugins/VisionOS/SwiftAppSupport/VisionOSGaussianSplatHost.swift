import Combine
import Foundation
import Metal
import PolySpatialRealityKit
import RealityKit

/// Native visionOS 27.0+ RealityKit Gaussian Splat host compiled into the
/// `Unity-VisionOS` main app target (via PolySpatial's `SwiftAppSupport` convention),
/// where `PolySpatialRealityKit.swiftmodule` is available.
///
/// Expects compact 16-byte-aligned records produced by `VisionOSGaussianSplatBufferPacker`:
/// - offset  0 (12 B): position           (`.float3`, RUB, 16-byte aligned)
/// - offset 12 ( 2 B): opacity            (`.half`,  linear [0, 1], 4-byte aligned, +2 B zero pad)
/// - offset 16 ( 8 B): rotation           (`.half4`, normalized scalar-first w,x,y,z in RUB, 16-byte aligned)
/// - offset 24 ( 6 B): scale              (`.half3`, log-space, `scaleActivation = .exponential`, 8-byte aligned, +2 B zero pad)
/// - offset 32 (6*(deg+1)^2 B): sphericalHarmonics (`.half3`, channel-major, 16-byte aligned)
///
/// `VisionOSGaussianSplatBufferPacker` defaults to RealityKit's 400,000-splat single-component
/// budget so digital twins attach as one globally depth-sorted `GaussianSplatComponent`. If a
/// larger budget is passed or an OS/device enforces a lower per-resource limit, chunks attach
/// across child `Entity` nodes referencing the same single `LowLevelBuffer` via byte offsets
/// (zero extra GPU memory copy).
///
/// Invoked from `UnityFramework` via `VisionOSGaussianSplatBridge.swift` using
/// `NSClassFromString("MirageXRVisionOSGaussianSplatHost")`.
@available(visionOS 27.0, *)
@MainActor
private final class MirageXRVisionOSGaussianSplatRegistry {
    static let shared = MirageXRVisionOSGaussianSplatRegistry()

    private static let offsetPosition = 0
    private static let offsetOpacity = 12
    private static let offsetRotation = 16
    private static let offsetScale = 24
    private static let offsetSh = 32
    private static let minAdaptiveChunkSize = 50_000

    private struct SplatEntry {
        let entity: Entity
        // Retain the single shared LowLevelBuffer for the lifetime of the container Entity because
        // GaussianSplatResource.BufferResource references it without copying.
        let buffer: LowLevelBuffer
        // Retain RealityKit RenderingChanged subscriptions until unload.
        let subscriptions: [any Cancellable]
    }

    private var entries: [Int32: SplatEntry] = [:]
    private(set) var lastError: String = ""
    private(set) var lastRenderingStatus: String = ""

    private func recordError(_ message: String) {
        lastError = message
        print("[VisionOSGaussianSplatHost] \(message)")
    }

    func hasPolySpatialEntity(parentInstanceId: Int32) -> Bool {
        return !PolySpatialWindowManagerAccess.entitiesForUnityInstanceId(id: parentInstanceId).isEmpty
    }

    func load(
        handleId: Int32,
        parentInstanceId: Int32,
        splatCount: Int,
        shDegree: Int,
        strideBytes: Int,
        dataPtr: UnsafeRawPointer,
        byteLength: Int,
        chunkCounts: [Int]
    ) -> Bool {
        lastError = ""
        lastRenderingStatus = ""
        unload(handleId: handleId)

        let clampedDegree = max(0, min(shDegree, 3))
        let coeffsPerChannel = (clampedDegree + 1) * (clampedDegree + 1)
        let minStride = ((Self.offsetSh + coeffsPerChannel * 3 * MemoryLayout<UInt16>.size) + 15) & ~0xF

        guard splatCount > 0, strideBytes >= minStride, (strideBytes & 0xF) == 0, byteLength > 0 else {
            recordError("Invalid splat payload parameters: count=\(splatCount), stride=\(strideBytes), minStride=\(minStride), byteLength=\(byteLength).")
            return false
        }

        let (expectedBytes, overflow) = splatCount.multipliedReportingOverflow(by: strideBytes)
        guard !overflow, byteLength == expectedBytes else {
            recordError("Buffer length mismatch: byteLength=\(byteLength), expected=\(expectedBytes).")
            return false
        }

        let resolvedChunks: [Int]
        if chunkCounts.isEmpty {
            resolvedChunks = [splatCount]
        } else {
            let chunkSum = chunkCounts.reduce(0, +)
            guard chunkSum == splatCount, chunkCounts.allSatisfy({ $0 > 0 }) else {
                recordError("Chunk counts sum (\(chunkSum)) does not match splatCount (\(splatCount)).")
                return false
            }
            resolvedChunks = chunkCounts
        }

        let alignedCapacity = (byteLength + 15) & ~0xF
        if let device = MTLCreateSystemDefaultDevice(), alignedCapacity > device.maxBufferLength {
            recordError("Requested buffer \(alignedCapacity) B exceeds Metal maxBufferLength \(device.maxBufferLength) B.")
            return false
        }

        let parentEntities = PolySpatialWindowManagerAccess.entitiesForUnityInstanceId(id: parentInstanceId)
        guard let parentEntity = parentEntities.first else {
            recordError("No PolySpatial RealityKit Entity found for Unity instanceId=\(parentInstanceId).")
            return false
        }

        let degree: GaussianSplatResource.SphericalHarmonicDegree
        switch clampedDegree {
        case 0: degree = .zero
        case 1: degree = .first
        case 2: degree = .second
        default: degree = .third
        }

        do {
            let mb = Double(alignedCapacity) / (1024.0 * 1024.0)
            let chunkDesc = resolvedChunks.count == 1 ? "1 chunk" : "\(resolvedChunks.count) interleaved chunks"
            print(String(
                format: "[VisionOSGaussianSplatHost] Allocating LowLevelBuffer: %.1f MB (%d splats, %@, SH=%d, stride=%d B).",
                mb, splatCount, chunkDesc, clampedDegree, strideBytes
            ))

            let lowLevelBuffer = try LowLevelBuffer(
                descriptor: .init(capacity: alignedCapacity, sizeMultiple: 16)
            )
            lowLevelBuffer.bytesUsed = alignedCapacity

            var copied = false
            lowLevelBuffer.withUnsafeMutableBytes { dst in
                guard dst.count >= byteLength, let dstBase = dst.baseAddress else {
                    recordError("LowLevelBuffer backing store too small: dst=\(dst.count) < byteLength=\(byteLength).")
                    return
                }
                dstBase.copyMemory(from: dataPtr, byteCount: byteLength)
                if alignedCapacity > byteLength && dst.count >= alignedCapacity {
                    dstBase.advanced(by: byteLength).initializeMemory(as: UInt8.self, repeating: 0, count: alignedCapacity - byteLength)
                }
                copied = true
            }

            guard copied else {
                return false
            }

            let rootEntity = Entity()
            rootEntity.name = "MirageXR_GaussianSplat_\(handleId)"

            var attachedChunkEntities: [Entity] = []
            var splatOffset = 0
            let useSingleDirectEntity = resolvedChunks.count == 1

            for chunkSize in resolvedChunks {
                try attachChunkRecursive(
                    lowLevelBuffer: lowLevelBuffer,
                    startSplat: splatOffset,
                    count: chunkSize,
                    strideBytes: strideBytes,
                    degree: degree,
                    rootEntity: rootEntity,
                    attachDirectlyToRoot: useSingleDirectEntity,
                    attachedChunkEntities: &attachedChunkEntities
                )
                splatOffset += chunkSize
            }

            parentEntity.addChild(rootEntity)

            var subscriptions: [any Cancellable] = []
            if let scene = rootEntity.scene ?? parentEntity.scene {
                for chunkEntity in attachedChunkEntities {
                    let entityName = chunkEntity.name
                    let sub: any Cancellable = scene.subscribe(
                        to: GaussianSplatEvents.RenderingChanged.self,
                        on: chunkEntity
                    ) { [weak self] event in
                        let statusName: String
                        switch event.renderingStatus {
                        case .normal: statusName = "normal"
                        case .medium: statusName = "medium"
                        case .low: statusName = "low"
                        @unknown default: statusName = "unknown(\(event.renderingStatus.rawValue))"
                        }
                        let summary = "RenderingChanged (\(entityName)): status=\(statusName), isRenderingLimited=\(event.isRenderingLimited)"
                        print("[VisionOSGaussianSplatHost] \(summary)")
                        Task { @MainActor in
                            self?.lastRenderingStatus = summary
                        }
                    }
                    subscriptions.append(sub)
                }
            }

            entries[handleId] = SplatEntry(entity: rootEntity, buffer: lowLevelBuffer, subscriptions: subscriptions)
            let attachedDesc = attachedChunkEntities.count == 1 ? "1 RealityKit GaussianSplatComponent" : "\(attachedChunkEntities.count) interleaved RealityKit GaussianSplatComponents"
            print("[VisionOSGaussianSplatHost] Attached \(splatCount) splats across \(attachedDesc) (subscriptions=\(subscriptions.count)).")
            return true
        } catch {
            recordError("Failed to create RealityKit GaussianSplatComponent: \(error)")
            return false
        }
    }

    private func attachChunkRecursive(
        lowLevelBuffer: LowLevelBuffer,
        startSplat: Int,
        count: Int,
        strideBytes: Int,
        degree: GaussianSplatResource.SphericalHarmonicDegree,
        rootEntity: Entity,
        attachDirectlyToRoot: Bool,
        attachedChunkEntities: inout [Entity]
    ) throws {
        let baseByteOffset = startSplat * strideBytes

        let positionDescriptor = GaussianSplatResource.BufferDescriptor(
            buffer: lowLevelBuffer,
            format: .float3,
            stride: strideBytes,
            offset: baseByteOffset + Self.offsetPosition
        )
        let opacityDescriptor = GaussianSplatResource.BufferDescriptor(
            buffer: lowLevelBuffer,
            format: .half,
            stride: strideBytes,
            offset: baseByteOffset + Self.offsetOpacity
        )
        let rotationDescriptor = GaussianSplatResource.BufferDescriptor(
            buffer: lowLevelBuffer,
            format: .half4,
            stride: strideBytes,
            offset: baseByteOffset + Self.offsetRotation
        )
        let scaleDescriptor = GaussianSplatResource.BufferDescriptor(
            buffer: lowLevelBuffer,
            format: .half3,
            stride: strideBytes,
            offset: baseByteOffset + Self.offsetScale
        )
        let shDescriptor = GaussianSplatResource.BufferDescriptor(
            buffer: lowLevelBuffer,
            format: .half3,
            stride: strideBytes,
            offset: baseByteOffset + Self.offsetSh
        )

        do {
            let bufferResource = try GaussianSplatResource.BufferResource(
                count: count,
                position: positionDescriptor,
                scale: scaleDescriptor,
                rotation: rotationDescriptor,
                opacity: opacityDescriptor,
                sphericalHarmonics: (shDescriptor, degree)
            )

            let splatResource = GaussianSplatResource(bufferResource)
            // VisionOSGaussianSplatBufferPacker supplies log-scales in Float16 (for full precision)
            // and linear opacities in [0, 1].
            splatResource.scaleActivation = .exponential
            splatResource.opacityActivation = .identity

            let component = GaussianSplatComponent(splatResource)
            if attachDirectlyToRoot {
                rootEntity.components.set(component)
                attachedChunkEntities.append(rootEntity)
            } else {
                let child = Entity()
                child.name = "Chunk_\(attachedChunkEntities.count)"
                child.components.set(component)
                rootEntity.addChild(child)
                attachedChunkEntities.append(child)
            }
        } catch {
            // If RealityKit enforces a lower per-resource cap on a particular OS/device,
            // adaptively halve this chunk using the same shared LowLevelBuffer.
            let errorText = "\(error)".lowercased()
            let looksLikeCountLimit = count > Self.minAdaptiveChunkSize &&
                (errorText.contains("maximum") || errorText.contains("limit") || errorText.contains("points"))
            guard looksLikeCountLimit else {
                throw error
            }

            let leftCount = count / 2
            let rightCount = count - leftCount
            try attachChunkRecursive(
                lowLevelBuffer: lowLevelBuffer,
                startSplat: startSplat,
                count: leftCount,
                strideBytes: strideBytes,
                degree: degree,
                rootEntity: rootEntity,
                attachDirectlyToRoot: false,
                attachedChunkEntities: &attachedChunkEntities
            )
            try attachChunkRecursive(
                lowLevelBuffer: lowLevelBuffer,
                startSplat: startSplat + leftCount,
                count: rightCount,
                strideBytes: strideBytes,
                degree: degree,
                rootEntity: rootEntity,
                attachDirectlyToRoot: false,
                attachedChunkEntities: &attachedChunkEntities
            )
        }
    }

    func setVisible(handleId: Int32, visible: Bool) {
        entries[handleId]?.entity.isEnabled = visible
    }

    func unload(handleId: Int32) {
        guard let entry = entries.removeValue(forKey: handleId) else {
            return
        }
        for sub in entry.subscriptions {
            sub.cancel()
        }
        entry.entity.removeFromParent()
    }
}

private func runOnMainActorSync<T>(_ work: @MainActor () -> T) -> T {
    if Thread.isMainThread {
        return MainActor.assumeIsolated(work)
    }
    return DispatchQueue.main.sync {
        MainActor.assumeIsolated(work)
    }
}

@objc(MirageXRVisionOSGaussianSplatHost)
public final class MirageXRVisionOSGaussianSplatHost: NSObject {
    @objc public static func isSupported() -> NSNumber {
        if #available(visionOS 27.0, *) {
            return NSNumber(value: true)
        }
        return NSNumber(value: false)
    }

    @objc public static func lastErrorMessage() -> NSString {
        guard #available(visionOS 27.0, *) else {
            return "RealityKit GaussianSplatComponent requires visionOS 27.0 or newer." as NSString
        }
        let message = runOnMainActorSync {
            MirageXRVisionOSGaussianSplatRegistry.shared.lastError
        }
        return message as NSString
    }

    @objc public static func lastRenderingStatusMessage() -> NSString {
        guard #available(visionOS 27.0, *) else {
            return "" as NSString
        }
        let message = runOnMainActorSync {
            MirageXRVisionOSGaussianSplatRegistry.shared.lastRenderingStatus
        }
        return message as NSString
    }

    @objc public static func hasPolySpatialEntity(_ parentInstanceId: NSNumber) -> NSNumber {
        guard #available(visionOS 27.0, *) else {
            return NSNumber(value: false)
        }
        let id = parentInstanceId.int32Value
        let exists = runOnMainActorSync {
            MirageXRVisionOSGaussianSplatRegistry.shared.hasPolySpatialEntity(parentInstanceId: id)
        }
        return NSNumber(value: exists)
    }

    @objc public static func loadGaussianSplat(_ params: NSDictionary) -> NSNumber {
        guard #available(visionOS 27.0, *) else {
            return NSNumber(value: false)
        }
        guard
            let handleId = (params["handleId"] as? NSNumber)?.int32Value,
            let parentInstanceId = (params["parentInstanceId"] as? NSNumber)?.int32Value,
            let splatCount = (params["splatCount"] as? NSNumber)?.intValue,
            let shDegree = (params["shDegree"] as? NSNumber)?.intValue,
            let strideBytes = (params["strideBytes"] as? NSNumber)?.intValue,
            let dataPtrValue = params["dataPtr"] as? NSValue,
            let rawPtr = dataPtrValue.pointerValue,
            let byteLength = (params["byteLength"] as? NSNumber)?.intValue
        else {
            print("[VisionOSGaussianSplatHost] Missing required parameters in loadGaussianSplat.")
            return NSNumber(value: false)
        }

        let chunkNumbers = (params["chunkCounts"] as? [NSNumber]) ?? []
        let chunkCounts = chunkNumbers.map { $0.intValue }

        let loaded = runOnMainActorSync {
            MirageXRVisionOSGaussianSplatRegistry.shared.load(
                handleId: handleId,
                parentInstanceId: parentInstanceId,
                splatCount: splatCount,
                shDegree: shDegree,
                strideBytes: strideBytes,
                dataPtr: UnsafeRawPointer(rawPtr),
                byteLength: byteLength,
                chunkCounts: chunkCounts
            )
        }
        return NSNumber(value: loaded)
    }

    @objc public static func setGaussianSplatVisible(_ params: NSDictionary) {
        guard #available(visionOS 27.0, *) else { return }
        guard
            let handleId = (params["handleId"] as? NSNumber)?.int32Value,
            let visible = (params["visible"] as? NSNumber)?.boolValue
        else {
            return
        }
        runOnMainActorSync {
            MirageXRVisionOSGaussianSplatRegistry.shared.setVisible(handleId: handleId, visible: visible)
        }
    }

    @objc public static func unloadGaussianSplat(_ handleId: NSNumber) {
        guard #available(visionOS 27.0, *) else { return }
        let id = handleId.int32Value
        runOnMainActorSync {
            MirageXRVisionOSGaussianSplatRegistry.shared.unload(handleId: id)
        }
    }
}
