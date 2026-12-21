import Foundation
import PhotosUI
import UIKit
import UniformTypeIdentifiers

public typealias NativePickCallback = @convention(c) (UnsafePointer<CChar>?) -> Void

private enum VisionOSPickerKind {
    case image
    case video
    case audio
}

private final class VisionOSMediaPickerCoordinator: NSObject, PHPickerViewControllerDelegate, UIDocumentPickerDelegate, UIAdaptivePresentationControllerDelegate {
    static var active: VisionOSMediaPickerCoordinator?

    private let callback: NativePickCallback
    private let defaultExtension: String
    private var completed = false

    init(callback: @escaping NativePickCallback, defaultExtension: String) {
        self.callback = callback
        self.defaultExtension = defaultExtension
        super.init()
    }

    func finish(with path: String?) {
        guard !completed else { return }
        completed = true
        let cb = callback
        DispatchQueue.main.async {
            if let path = path {
                path.withCString { cStr in
                    cb(cStr)
                }
            } else {
                cb(nil)
            }
            if VisionOSMediaPickerCoordinator.active === self {
                VisionOSMediaPickerCoordinator.active = nil
            }
        }
    }

    func presentationControllerDidDismiss(_ presentationController: UIPresentationController) {
        finish(with: nil)
    }

    // MARK: - PHPickerViewControllerDelegate

    func picker(_ picker: PHPickerViewController, didFinishPicking results: [PHPickerResult]) {
        picker.dismiss(animated: true)

        guard let result = results.first else {
            finish(with: nil)
            return
        }

        let provider = result.itemProvider
        let targetType: UTType = (defaultExtension == "mp4") ? .movie : .image

        if provider.hasItemConformingToTypeIdentifier(targetType.identifier) {
            copyFileRepresentation(from: provider, typeIdentifier: targetType.identifier)
            return
        }

        if let fallbackId = provider.registeredTypeIdentifiers.first {
            copyFileRepresentation(from: provider, typeIdentifier: fallbackId)
            return
        }

        finish(with: nil)
    }

    private func copyFileRepresentation(from provider: NSItemProvider, typeIdentifier: String) {
        provider.loadFileRepresentation(forTypeIdentifier: typeIdentifier) { [weak self] url, error in
            guard let self = self else { return }
            guard error == nil, let sourceUrl = url else {
                print("[VisionOSMediaPicker] Failed to load item representation: \(String(describing: error))")
                self.finish(with: nil)
                return
            }

            let destPath = self.copyToTemp(sourceUrl: sourceUrl)
            self.finish(with: destPath)
        }
    }

    // MARK: - UIDocumentPickerDelegate

    func documentPicker(_ controller: UIDocumentPickerViewController, didPickDocumentsAt urls: [URL]) {
        guard let url = urls.first else {
            finish(with: nil)
            return
        }

        let accessed = url.startAccessingSecurityScopedResource()
        defer {
            if accessed {
                url.stopAccessingSecurityScopedResource()
            }
        }

        let destPath = copyToTemp(sourceUrl: url)
        finish(with: destPath)
    }

    func documentPickerWasCancelled(_ controller: UIDocumentPickerViewController) {
        finish(with: nil)
    }

    private func copyToTemp(sourceUrl: URL) -> String? {
        let ext = sourceUrl.pathExtension.isEmpty ? defaultExtension : sourceUrl.pathExtension.lowercased()
        let destUrl = URL(fileURLWithPath: NSTemporaryDirectory())
            .appendingPathComponent("MirageXR_Picked_\(UUID().uuidString).\(ext)")
        do {
            if FileManager.default.fileExists(atPath: destUrl.path) {
                try FileManager.default.removeItem(at: destUrl)
            }
            try FileManager.default.copyItem(at: sourceUrl, to: destUrl)
            return destUrl.path
        } catch {
            print("[VisionOSMediaPicker] Failed copying picked file: \(error)")
            return nil
        }
    }
}

private func findTopViewController() -> UIViewController? {
    let windowScenes = UIApplication.shared.connectedScenes
        .compactMap { $0 as? UIWindowScene }
        .filter { $0.activationState == .foregroundActive || $0.activationState == .foregroundInactive }

    let keyWindow = windowScenes
        .flatMap { $0.windows }
        .first(where: { $0.isKeyWindow })
        ?? windowScenes.flatMap { $0.windows }.first

    guard var topController = keyWindow?.rootViewController else {
        return nil
    }

    while let presented = topController.presentedViewController {
        topController = presented
    }
    return topController
}

private func presentVisionOSPicker(kind: VisionOSPickerKind, callback: @escaping NativePickCallback) {
    DispatchQueue.main.async {
        if VisionOSMediaPickerCoordinator.active != nil {
            callback(nil)
            return
        }

        guard let presenter = findTopViewController() else {
            print("[VisionOSMediaPicker] No active UIViewController found to present picker.")
            callback(nil)
            return
        }

        switch kind {
        case .image:
            let coordinator = VisionOSMediaPickerCoordinator(callback: callback, defaultExtension: "jpg")
            VisionOSMediaPickerCoordinator.active = coordinator
            var config = PHPickerConfiguration()
            config.selectionLimit = 1
            config.filter = .images
            let picker = PHPickerViewController(configuration: config)
            picker.delegate = coordinator
            picker.presentationController?.delegate = coordinator
            presenter.present(picker, animated: true)

        case .video:
            let coordinator = VisionOSMediaPickerCoordinator(callback: callback, defaultExtension: "mp4")
            VisionOSMediaPickerCoordinator.active = coordinator
            var config = PHPickerConfiguration()
            config.selectionLimit = 1
            config.filter = .videos
            let picker = PHPickerViewController(configuration: config)
            picker.delegate = coordinator
            picker.presentationController?.delegate = coordinator
            presenter.present(picker, animated: true)

        case .audio:
            let coordinator = VisionOSMediaPickerCoordinator(callback: callback, defaultExtension: "wav")
            VisionOSMediaPickerCoordinator.active = coordinator
            let types: [UTType] = [.wav, .mp3, .mpeg4Audio, .audio]
            let picker = UIDocumentPickerViewController(forOpeningContentTypes: types, asCopy: true)
            picker.allowsMultipleSelection = false
            picker.delegate = coordinator
            picker.presentationController?.delegate = coordinator
            presenter.present(picker, animated: true)
        }
    }
}

@_cdecl("VisionOS_PickImage")
public func visionOS_PickImage(_ callback: @escaping NativePickCallback) {
    presentVisionOSPicker(kind: .image, callback: callback)
}

@_cdecl("VisionOS_PickVideo")
public func visionOS_PickVideo(_ callback: @escaping NativePickCallback) {
    presentVisionOSPicker(kind: .video, callback: callback)
}

@_cdecl("VisionOS_PickAudio")
public func visionOS_PickAudio(_ callback: @escaping NativePickCallback) {
    presentVisionOSPicker(kind: .audio, callback: callback)
}
