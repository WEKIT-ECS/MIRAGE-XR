import Foundation
import Metal
import PolySpatialRealityKit
import RealityKit

/// Native visionOS 27.0+ RealityKit Gaussian Splat host compiled into the
/// `Unity-VisionOS` main app target (via PolySpatial's `SwiftAppSupport` convention),
/// where `PolySpatialRealityKit.swiftmodule` is available.
///
/// Invoked from `UnityFramework` via `VisionOSGaussianSplatBridge.swift` using
/// `NSClassFromString("MirageXRVisionOSGaussianSplatHost")`.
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
            print("[VisionOSGaussianSplatHost] Invalid splat payload parameters.")
            return false
        }

        let parentEntities = PolySpatialWindowManagerAccess.entitiesForUnityInstanceId(id: parentInstanceId)
        guard let parentEntity = parentEntities.first else {
            print("[VisionOSGaussianSplatHost] No PolySpatial RealityKit Entity found for Unity instanceId=\(parentInstanceId).")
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
            let floatsPerSplat = (params["floatsPerSplat"] as? NSNumber)?.intValue,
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
                floatsPerSplat: floatsPerSplat,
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
