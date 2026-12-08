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
    _ byteLength: Int64,
    _ chunkCountsPtr: UnsafePointer<Int32>?,
    _ chunkCount: Int32
) -> Int32 {
    guard let hostClass = resolveHostClass(), let dataPtr, byteLength > 0 else {
        return 0
    }

    var chunks: [NSNumber] = []
    if let chunkCountsPtr, chunkCount > 0 {
        chunks.reserveCapacity(Int(chunkCount))
        for i in 0..<Int(chunkCount) {
            chunks.append(NSNumber(value: chunkCountsPtr[i]))
        }
    } else if splatCount > 0 {
        chunks.append(NSNumber(value: splatCount))
    }

    let params: NSDictionary = [
        "handleId": NSNumber(value: handleId),
        "parentInstanceId": NSNumber(value: parentInstanceId),
        "splatCount": NSNumber(value: splatCount),
        "shDegree": NSNumber(value: shDegree),
        "strideBytes": NSNumber(value: strideBytes),
        "dataPtr": NSValue(pointer: dataPtr),
        "byteLength": NSNumber(value: byteLength),
        "chunkCounts": chunks as NSArray,
    ]
    let result = hostClass.perform(
        Selector(("loadGaussianSplat:")),
        with: params
    )?.takeUnretainedValue() as? NSNumber
    return (result?.boolValue ?? false) ? 1 : 0
}

@_cdecl("MirageXR_VisionOS_GetLastGaussianSplatError")
public func MirageXR_VisionOS_GetLastGaussianSplatError(
    _ buffer: UnsafeMutablePointer<CChar>?,
    _ bufferCapacity: Int32
) -> Int32 {
    return copyHostString(selectorName: "lastErrorMessage", buffer: buffer, bufferCapacity: bufferCapacity)
}

@_cdecl("MirageXR_VisionOS_GetLastGaussianSplatStatus")
public func MirageXR_VisionOS_GetLastGaussianSplatStatus(
    _ buffer: UnsafeMutablePointer<CChar>?,
    _ bufferCapacity: Int32
) -> Int32 {
    return copyHostString(selectorName: "lastRenderingStatusMessage", buffer: buffer, bufferCapacity: bufferCapacity)
}

private func copyHostString(
    selectorName: String,
    buffer: UnsafeMutablePointer<CChar>?,
    bufferCapacity: Int32
) -> Int32 {
    guard let hostClass = resolveHostClass(), let buffer, bufferCapacity > 1 else {
        return 0
    }
    guard let message = hostClass.perform(Selector((selectorName)))?.takeUnretainedValue() as? NSString else {
        buffer[0] = 0
        return 0
    }
    let utf8 = Array((message as String).utf8)
    let copyLen = min(utf8.count, Int(bufferCapacity) - 1)
    for i in 0..<copyLen {
        buffer[i] = CChar(bitPattern: utf8[i])
    }
    buffer[copyLen] = 0
    return Int32(copyLen)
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
