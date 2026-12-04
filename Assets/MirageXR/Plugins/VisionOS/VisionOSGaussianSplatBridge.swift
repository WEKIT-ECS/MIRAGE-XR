import Foundation

/// C-ABI bridge compiled into `UnityFramework` so IL2CPP `[DllImport("__Internal")]`
/// calls link directly without importing `PolySpatialRealityKit` (which only exists
/// on the `Unity-VisionOS` app target).
///
/// Dispatches to `@objc(MirageXRVisionOSGaussianSplatHost)` compiled into the
/// `Unity-VisionOS` app target via `SwiftAppSupport/VisionOSGaussianSplatHost.swift`.
/// Uses explicit `Int32` (0/1) for booleans and `Int64` for byteLength to match IL2CPP's
/// default C ABI widths cleanly.
private func resolveHostClass() -> NSObject.Type? {
    return NSClassFromString("MirageXRVisionOSGaussianSplatHost") as? NSObject.Type
}

@_cdecl("MirageXR_VisionOS_IsGaussianSplatSupported")
public func MirageXR_VisionOS_IsGaussianSplatSupported() -> Int32 {
    guard let hostClass = resolveHostClass() else {
        return 0
    }
    let result = hostClass.perform(Selector(("isSupported")))?.takeUnretainedValue() as? NSNumber
    return (result?.boolValue ?? false) ? 1 : 0
}

@_cdecl("MirageXR_VisionOS_HasPolySpatialEntity")
public func MirageXR_VisionOS_HasPolySpatialEntity(_ parentInstanceId: Int32) -> Int32 {
    guard let hostClass = resolveHostClass() else {
        return 0
    }
    let result = hostClass.perform(
        Selector(("hasPolySpatialEntity:")),
        with: NSNumber(value: parentInstanceId)
    )?.takeUnretainedValue() as? NSNumber
    return (result?.boolValue ?? false) ? 1 : 0
}

@_cdecl("MirageXR_VisionOS_LoadGaussianSplat")
public func MirageXR_VisionOS_LoadGaussianSplat(
    _ handleId: Int32,
    _ parentInstanceId: Int32,
    _ splatCount: Int32,
    _ shDegree: Int32,
    _ strideBytes: Int32,
    _ dataPtr: UnsafeRawPointer?,
    _ byteLength: Int64
) -> Int32 {
    guard let hostClass = resolveHostClass(), let dataPtr, byteLength > 0 else {
        return 0
    }
    let params: NSDictionary = [
        "handleId": NSNumber(value: handleId),
        "parentInstanceId": NSNumber(value: parentInstanceId),
        "splatCount": NSNumber(value: splatCount),
        "shDegree": NSNumber(value: shDegree),
        "strideBytes": NSNumber(value: strideBytes),
        "dataPtr": NSValue(pointer: dataPtr),
        "byteLength": NSNumber(value: byteLength),
    ]
    let result = hostClass.perform(
        Selector(("loadGaussianSplat:")),
        with: params
    )?.takeUnretainedValue() as? NSNumber
    return (result?.boolValue ?? false) ? 1 : 0
}

@_cdecl("MirageXR_VisionOS_SetGaussianSplatVisible")
public func MirageXR_VisionOS_SetGaussianSplatVisible(_ handleId: Int32, _ visible: Int32) {
    guard let hostClass = resolveHostClass() else {
        return
    }
    let params: NSDictionary = [
        "handleId": NSNumber(value: handleId),
        "visible": NSNumber(value: visible != 0),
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
