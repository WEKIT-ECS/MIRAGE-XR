import Foundation
import Metal
import PolySpatialRealityKit
import RealityKit

/// Native visionOS 27.0+ RealityKit Gaussian Splat host compiled into the
/// `Unity-VisionOS` main app target (via PolySpatial's `SwiftAppSupport` convention),
/// where `PolySpatialRealityKit.swiftmodule` is available.
///
/// Expects compact 16-byte-aligned records produced by `VisionOSGaussianSplatBufferPacker`:
/// - offset  0 (12 B): position (`.float3`, RUB)
/// - offset 12 ( 6 B): scale    (`.half3`, log-space, `scaleActivation = .exponential`)
/// - offset 18 ( 2 B): opacity  (`.half`,  linear [0, 1], `opacityActivation = .identity`)
/// - offset 20 ( 8 B): rotation (`.half4`, normalized scalar-first w,x,y,z in RUB)
/// - offset 28 (6*(deg+1)^2 B): sphericalHarmonics (`.half3`, channel-major)
///
/// Invoked from `UnityFramework` via `VisionOSGaussianSplatBridge.swift` using
/// `NSClassFromString("MirageXRVisionOSGaussianSplatHost")`.
@available(visionOS 27.0, *)
@MainActor
private final class MirageXRVisionOSGaussianSplatRegistry {
    static let shared = MirageXRVisionOSGaussianSplatRegistry()

    private static let offsetPosition = 0
    private static let offsetScale = 12
    private static let offsetOpacity = 18
    private static let offsetRotation = 20
    private static let offsetSh = 28

    private struct SplatEntry {
        let entity: Entity
        // Retain the LowLevelBuffer for the lifetime of the Entity because
        // GaussianSplatResource.BufferResource references it without copying.
        let buffer: LowLevelBuffer
    }

    private var entries: [Int32: SplatEntry] = [:]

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
        byteLength: Int
    ) -> Bool {
        unload(handleId: handleId)

        let clampedDegree = max(0, min(shDegree, 3))
        let coeffsPerChannel = (clampedDegree + 1) * (clampedDegree + 1)
        let minStride = ((Self.offsetSh + coeffsPerChannel * 3 * MemoryLayout<UInt16>.size) + 15) & ~0xF

        guard splatCount > 0, strideBytes >= minStride, (strideBytes & 0xF) == 0, byteLength > 0 else {
            print("[VisionOSGaussianSplatHost] Invalid splat payload parameters: count=\(splatCount), stride=\(strideBytes), minStride=\(minStride), byteLength=\(byteLength).")
            return false
        }

        let (expectedBytes, overflow) = splatCount.multipliedReportingOverflow(by: strideBytes)
        guard !overflow, byteLength == expectedBytes else {
            print("[VisionOSGaussianSplatHost] Buffer length mismatch: byteLength=\(byteLength), expected=\(expectedBytes).")
            return false
        }

        let alignedCapacity = (byteLength + 15) & ~0xF
        if let device = MTLCreateSystemDefaultDevice(), alignedCapacity > device.maxBufferLength {
            print("[VisionOSGaussianSplatHost] Requested buffer \(alignedCapacity) B exceeds Metal maxBufferLength \(device.maxBufferLength) B.")
            return false
        }

        let parentEntities = PolySpatialWindowManagerAccess.entitiesForUnityInstanceId(id: parentInstanceId)
        guard let parentEntity = parentEntities.first else {
            print("[VisionOSGaussianSplatHost] No PolySpatial RealityKit Entity found for Unity instanceId=\(parentInstanceId).")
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
            print(String(format: "[VisionOSGaussianSplatHost] Allocating LowLevelBuffer: %.1f MB (%d splats, SH=%d, stride=%d B).", mb, splatCount, clampedDegree, strideBytes))

            let lowLevelBuffer = try LowLevelBuffer(
                descriptor: .init(capacity: alignedCapacity, sizeMultiple: 16)
            )
            lowLevelBuffer.bytesUsed = alignedCapacity

            var copied = false
            lowLevelBuffer.replaceUnsafeMutableBytes { dst in
                guard dst.count >= byteLength, let dstBase = dst.baseAddress else {
                    print("[VisionOSGaussianSplatHost] LowLevelBuffer backing store too small: dst=\(dst.count) < byteLength=\(byteLength).")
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

            let positionDescriptor = GaussianSplatResource.BufferDescriptor(
                buffer: lowLevelBuffer,
                format: .float3,
                stride: strideBytes,
                offset: Self.offsetPosition
            )
            let scaleDescriptor = GaussianSplatResource.BufferDescriptor(
                buffer: lowLevelBuffer,
                format: .half3,
                stride: strideBytes,
                offset: Self.offsetScale
            )
            let opacityDescriptor = GaussianSplatResource.BufferDescriptor(
                buffer: lowLevelBuffer,
                format: .half,
                stride: strideBytes,
                offset: Self.offsetOpacity
            )
            let rotationDescriptor = GaussianSplatResource.BufferDescriptor(
                buffer: lowLevelBuffer,
                format: .half4,
                stride: strideBytes,
                offset: Self.offsetRotation
            )
            let shDescriptor = GaussianSplatResource.BufferDescriptor(
                buffer: lowLevelBuffer,
                format: .half3,
                stride: strideBytes,
                offset: Self.offsetSh
            )

            let bufferResource = try GaussianSplatResource.BufferResource(
                count: splatCount,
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

            let splatEntity = Entity()
            splatEntity.name = "MirageXR_GaussianSplat_\(handleId)"
            splatEntity.components.set(GaussianSplatComponent(splatResource))

            parentEntity.addChild(splatEntity)
            entries[handleId] = SplatEntry(entity: splatEntity, buffer: lowLevelBuffer)
            return true
        } catch {
            print("[VisionOSGaussianSplatHost] Failed to create RealityKit GaussianSplatComponent: \(error)")
            return false
        }
    }

    func setVisible(handleId: Int32, visible: Bool) {
        entries[handleId]?.entity.isEnabled = visible
    }

    func unload(handleId: Int32) {
        guard let entry = entries.removeValue(forKey: handleId) else {
            return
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

        let loaded = runOnMainActorSync {
            MirageXRVisionOSGaussianSplatRegistry.shared.load(
                handleId: handleId,
                parentInstanceId: parentInstanceId,
                splatCount: splatCount,
                shDegree: shDegree,
                strideBytes: strideBytes,
                dataPtr: UnsafeRawPointer(rawPtr),
                byteLength: byteLength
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
