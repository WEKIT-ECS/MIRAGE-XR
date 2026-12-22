import Foundation
import SwiftUI

public typealias NativePickCallback = @convention(c) (UnsafePointer<CChar>?) -> Void

private final class VisionOSMediaPickerBridge {
    static let shared = VisionOSMediaPickerBridge()
    static let windowId = "MirageXRMediaPicker"
    static let completedNotification = Notification.Name("MirageXR.VisionOSMediaPicker.Completed")

    private var activeCallback: NativePickCallback?
    private var observer: NSObjectProtocol?

    private init() {}

    func open(kind: String, callback: @escaping NativePickCallback) {
        DispatchQueue.main.async { [weak self] in
            guard let self = self else { return }
            if self.activeCallback != nil {
                callback(nil)
                return
            }

            self.activeCallback = callback
            self.observer = NotificationCenter.default.addObserver(
                forName: Self.completedNotification,
                object: nil,
                queue: .main
            ) { [weak self] notification in
                let path = notification.userInfo?["path"] as? String
                self?.finish(with: path)
            }

            let openWindow = EnvironmentValues().openWindow
            openWindow(id: Self.windowId, value: kind)
        }
    }

    private func finish(with path: String?) {
        if let observer = observer {
            NotificationCenter.default.removeObserver(observer)
            self.observer = nil
        }

        guard let cb = activeCallback else {
            return
        }
        activeCallback = nil

        if let path = path {
            path.withCString { cStr in
                cb(cStr)
            }
        } else {
            cb(nil)
        }
    }
}

@_cdecl("VisionOS_PickImage")
public func visionOS_PickImage(_ callback: @escaping NativePickCallback) {
    VisionOSMediaPickerBridge.shared.open(kind: "image", callback: callback)
}

@_cdecl("VisionOS_PickVideo")
public func visionOS_PickVideo(_ callback: @escaping NativePickCallback) {
    VisionOSMediaPickerBridge.shared.open(kind: "video", callback: callback)
}

@_cdecl("VisionOS_PickAudio")
public func visionOS_PickAudio(_ callback: @escaping NativePickCallback) {
    VisionOSMediaPickerBridge.shared.open(kind: "audio", callback: callback)
}
