import Foundation

/// C-ABI bridge compiled into `UnityFramework` so IL2CPP `[DllImport("__Internal")]`
/// calls link directly without importing `PolySpatialRealityKit` (which only exists
/// on the `Unity-VisionOS` app target).
///
/// Dispatches to `@objc(MirageXRVisionOSGaussianSplatHost)` compiled into the
/// `Unity-VisionOS` app target via `SwiftAppSupport/VisionOSGaussianSplatHost.swift`.
private func resolveHostClass() -> NSObject.Type? {
    return NSClassFromString("MirageXRVisionOSGaussianSplatHost") as? NSObject.Type
}

@_cdecl("MirageXR_VisionOS_IsGaussianSplatSupported")
public func MirageXR_VisionOS_IsGaussianSplatSupported() -> Bool {
    guard let hostClass = resolveHostClass() else {
        return false
    }
    let result = hostClass.perform(Selector(("isSupported")))?.takeUnretainedValue() as? NSNumber
    return result?.boolValue ?? false
}

@_cdecl("MirageXR_VisionOS_HasPolySpatialEntity")
public func MirageXR_VisionOS_HasPolySpatialEntity(_ parentInstanceId: Int32) -> Bool {
    guard let hostClass = resolveHostClass() else {
        return false
    }
    let result = hostClass.perform(
        Selector(("hasPolySpatialEntity:")),
        with: NSNumber(value: parentInstanceId)
    )?.takeUnretainedValue() as? NSNumber
    return result?.boolValue ?? false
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
    guard let hostClass = resolveHostClass(), let dataPtr else {
        return false
    }
    let params: NSDictionary = [
        "handleId": NSNumber(value: handleId),
        "parentInstanceId": NSNumber(value: parentInstanceId),
        "splatCount": NSNumber(value: splatCount),
        "shDegree": NSNumber(value: shDegree),
        "floatsPerSplat": NSNumber(value: floatsPerSplat),
        "dataPtr": NSValue(pointer: dataPtr),
        "byteLength": NSNumber(value: byteLength),
    ]
    let result = hostClass.perform(
        Selector(("loadGaussianSplat:")),
        with: params
    )?.takeUnretainedValue() as? NSNumber
    return result?.boolValue ?? false
}

@_cdecl("MirageXR_VisionOS_SetGaussianSplatVisible")
public func MirageXR_VisionOS_SetGaussianSplatVisible(_ handleId: Int32, _ visible: Bool) {
    guard let hostClass = resolveHostClass() else {
        return
    }
    let params: NSDictionary = [
        "handleId": NSNumber(value: handleId),
        "visible": NSNumber(value: visible),
    ]
    _ = hostClass.perform(Selector(("setGaussianSplatVisible:")), with: params)
}

@_cdecl("MirageXR_VisionOS_UnloadGaussianSplat")
public func MirageXR_VisionOS_UnloadGaussianSplat(_ handleId: Int32) {
    guard let hostClass = resolveHostClass() else {
        return
    }
    _ = hostClass.perform(
        Selector(("unloadGaussianSplat:")),
        with: NSNumber(value: handleId)
    )
}
