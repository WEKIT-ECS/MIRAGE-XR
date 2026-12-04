import Foundation
import Metal
import PolySpatialRealityKit
import RealityKit

/// Native visionOS 27.0+ RealityKit Gaussian Splat bridge for Unity PolySpatial.
///
/// Attaches a RealityKit `Entity` carrying `GaussianSplatComponent` as a child of the
/// PolySpatial `Entity` mapped to Unity's `DigitalRoomTwinModel` GameObject so that
/// calibration anchoring, repositioning, scale, and hierarchy transforms stay in sync.
@available(visionOS 27.0, *)
@MainActor
private final class MirageXRVisionOSGaussianSplatRegistry {
    static let shared = MirageXRVisionOSGaussianSplatRegistry()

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
        floatsPerSplat: Int,
        dataPtr: UnsafeRawPointer,
        byteLength: Int
    ) -> Bool {
        unload(handleId: handleId)

        guard splatCount > 0, floatsPerSplat >= 14, byteLength > 0 else {
            print("[VisionOSGaussianSplatBridge] Invalid splat payload parameters.")
            return false
        }

        let parentEntities = PolySpatialWindowManagerAccess.entitiesForUnityInstanceId(id: parentInstanceId)
        guard let parentEntity = parentEntities.first else {
            print("[VisionOSGaussianSplatBridge] No PolySpatial RealityKit Entity found for Unity instanceId=\(parentInstanceId).")
            return false
        }

        let degree: GaussianSplatResource.SphericalHarmonicDegree
        switch shDegree {
        case 0: degree = .zero
        case 1: degree = .first
        case 2: degree = .second
        default: degree = .third
        }

        let floatSize = MemoryLayout<Float>.size
        let stride = floatsPerSplat * floatSize
        let alignedCapacity = (byteLength + 15) & ~0xF

        do {
            let lowLevelBuffer = try LowLevelBuffer(
                descriptor: .init(capacity: alignedCapacity, sizeMultiple: 16)
            )
            lowLevelBuffer.withUnsafeMutableBytes { dst in
                let src = UnsafeRawBufferPointer(start: dataPtr, count: byteLength)
                dst.copyMemory(from: src)
            }

            let positionDescriptor = GaussianSplatResource.BufferDescriptor(
                buffer: lowLevelBuffer,
                format: .float3,
                stride: stride,
                offset: 0
            )
            let scaleDescriptor = GaussianSplatResource.BufferDescriptor(
                buffer: lowLevelBuffer,
                format: .float3,
                stride: stride,
                offset: floatSize * 3
            )
            let rotationDescriptor = GaussianSplatResource.BufferDescriptor(
                buffer: lowLevelBuffer,
                format: .float4,
                stride: stride,
                offset: floatSize * 6
            )
            let opacityDescriptor = GaussianSplatResource.BufferDescriptor(
                buffer: lowLevelBuffer,
                format: .float,
                stride: stride,
                offset: floatSize * 10
            )
            let shDescriptor = GaussianSplatResource.BufferDescriptor(
                buffer: lowLevelBuffer,
                format: .float3,
                stride: stride,
                offset: floatSize * 11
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
            // VisionOSGaussianSplatBufferPacker already supplies linear scales and
            // sigmoid-activated opacities decoded from SPZ.
            splatResource.scaleActivation = .identity
            splatResource.opacityActivation = .identity

            let splatEntity = Entity()
            splatEntity.name = "MirageXR_GaussianSplat_\(handleId)"
            splatEntity.components.set(GaussianSplatComponent(splatResource))

            parentEntity.addChild(splatEntity)
            entries[handleId] = SplatEntry(entity: splatEntity, buffer: lowLevelBuffer)
            return true
        } catch {
            print("[VisionOSGaussianSplatBridge] Failed to create RealityKit GaussianSplatComponent: \(error)")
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

@_cdecl("MirageXR_VisionOS_IsGaussianSplatSupported")
public func MirageXR_VisionOS_IsGaussianSplatSupported() -> Bool {
    if #available(visionOS 27.0, *) {
        return true
    }
    return false
}

@_cdecl("MirageXR_VisionOS_HasPolySpatialEntity")
public func MirageXR_VisionOS_HasPolySpatialEntity(_ parentInstanceId: Int32) -> Bool {
    guard #available(visionOS 27.0, *) else { return false }
    return runOnMainActorSync {
        MirageXRVisionOSGaussianSplatRegistry.shared.hasPolySpatialEntity(parentInstanceId: parentInstanceId)
    }
}

@_cdecl("MirageXR_VisionOS_LoadGaussianSplat")
public func MirageXR_VisionOS_LoadGaussianSplat(
    _ handleId: Int32,
    _ parentInstanceId: Int32,
    _ splatCount: Int32,
    _ shDegree: Int32,
    _ floatsPerSplat: Int32,
    _ dataPtr: UnsafeRawPointer?,
    _ byteLength: Int32
) -> Bool {
    guard #available(visionOS 27.0, *), let dataPtr else { return false }
    return runOnMainActorSync {
        MirageXRVisionOSGaussianSplatRegistry.shared.load(
            handleId: handleId,
            parentInstanceId: parentInstanceId,
            splatCount: Int(splatCount),
            shDegree: Int(shDegree),
            floatsPerSplat: Int(floatsPerSplat),
            dataPtr: dataPtr,
            byteLength: Int(byteLength)
        )
    }
}

@_cdecl("MirageXR_VisionOS_SetGaussianSplatVisible")
public func MirageXR_VisionOS_SetGaussianSplatVisible(_ handleId: Int32, _ visible: Bool) {
    guard #available(visionOS 27.0, *) else { return }
    runOnMainActorSync {
        MirageXRVisionOSGaussianSplatRegistry.shared.setVisible(handleId: handleId, visible: visible)
    }
}

@_cdecl("MirageXR_VisionOS_UnloadGaussianSplat")
public func MirageXR_VisionOS_UnloadGaussianSplat(_ handleId: Int32) {
    guard #available(visionOS 27.0, *) else { return }
    runOnMainActorSync {
        MirageXRVisionOSGaussianSplatRegistry.shared.unload(handleId: handleId)
    }
}
