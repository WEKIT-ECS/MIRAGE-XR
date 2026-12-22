import CoreTransferable
import Foundation
import PhotosUI
import SwiftUI
import UniformTypeIdentifiers

struct MirageXRMediaPickerInjectedScene {
    @SceneBuilder
    static var scene: some Scene {
        WindowGroup(id: "MirageXRMediaPicker", for: String.self) { $kind in
            MirageXRMediaPickerHostView(kind: kind ?? "image")
        }
        .defaultSize(width: 680, height: 580)
    }
}

private enum MirageXRMediaPickerNotifications {
    static let completed = Notification.Name("MirageXR.VisionOSMediaPicker.Completed")
}

private func mirageXRCopiedTempURL(from sourceURL: URL, defaultExtension: String) throws -> URL {
    let ext = sourceURL.pathExtension.isEmpty ? defaultExtension : sourceURL.pathExtension.lowercased()
    let destURL = URL(fileURLWithPath: NSTemporaryDirectory())
        .appendingPathComponent("MirageXR_Picked_\(UUID().uuidString).\(ext)")
    if FileManager.default.fileExists(atPath: destURL.path) {
        try FileManager.default.removeItem(at: destURL)
    }
    try FileManager.default.copyItem(at: sourceURL, to: destURL)
    return destURL
}

private struct MirageXRPickedImageFile: Transferable {
    let url: URL

    static var transferRepresentation: some TransferRepresentation {
        FileRepresentation(importedContentType: .image) { received in
            let copied = try mirageXRCopiedTempURL(from: received.file, defaultExtension: "jpg")
            return Self(url: copied)
        }
    }
}

private struct MirageXRPickedVideoFile: Transferable {
    let url: URL

    static var transferRepresentation: some TransferRepresentation {
        FileRepresentation(importedContentType: .movie) { received in
            let copied = try mirageXRCopiedTempURL(from: received.file, defaultExtension: "mp4")
            return Self(url: copied)
        }
    }
}

private struct MirageXRMediaPickerHostView: View {
    let kind: String

    @Environment(\.dismissWindow) private var dismissWindow

    @State private var isPhotosPickerPresented = false
    @State private var isFileImporterPresented = false
    @State private var selectedPhotoItem: PhotosPickerItem?
    @State private var isCopying = false
    @State private var hasPresented = false
    @State private var completed = false

    private var isVideo: Bool { kind == "video" }
    private var isAudio: Bool { kind == "audio" }

    private var titleText: String {
        if isVideo { return "Select Video" }
        if isAudio { return "Select Audio" }
        return "Select Image"
    }

    private var allowedAudioTypes: [UTType] {
        [.wav, .mp3, .mpeg4Audio, .audio]
    }

    var body: some View {
        VStack(spacing: 16) {
            if isCopying {
                ProgressView()
                Text("Importing \(kind)...")
                    .font(.headline)
            } else {
                Text(titleText)
                    .font(.title2)
                Button("Open Picker") {
                    presentPicker()
                }
            }

            Button("Cancel", role: .cancel) {
                complete(with: nil)
            }
        }
        .padding(32)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .onAppear {
            if !hasPresented && !completed {
                hasPresented = true
                Task { @MainActor in
                    await Task.yield()
                    presentPicker()
                }
            }
        }
        .onDisappear {
            complete(with: nil, dismiss: false)
        }
        .photosPicker(
            isPresented: $isPhotosPickerPresented,
            selection: $selectedPhotoItem,
            matching: isVideo ? .videos : .images
        )
        .onChange(of: selectedPhotoItem) { _, newItem in
            guard let newItem else { return }
            isCopying = true
            Task {
                await handlePickedPhotoItem(newItem)
            }
        }
        .onChange(of: isPhotosPickerPresented) { oldValue, newValue in
            if oldValue && !newValue && !completed && !isCopying {
                Task { @MainActor in
                    try? await Task.sleep(nanoseconds: 350_000_000)
                    if !completed && !isCopying && selectedPhotoItem == nil && !isPhotosPickerPresented {
                        complete(with: nil)
                    }
                }
            }
        }
        .fileImporter(
            isPresented: $isFileImporterPresented,
            allowedContentTypes: allowedAudioTypes,
            allowsMultipleSelection: false,
            onCompletion: { result in
                handleFileImporterCompletion(result)
            },
            onCancellation: {
                complete(with: nil)
            }
        )
        .onChange(of: isFileImporterPresented) { oldValue, newValue in
            if oldValue && !newValue && !completed && !isCopying {
                Task { @MainActor in
                    try? await Task.sleep(nanoseconds: 350_000_000)
                    if !completed && !isCopying && !isFileImporterPresented {
                        complete(with: nil)
                    }
                }
            }
        }
    }

    private func presentPicker() {
        guard !completed else { return }
        if isAudio {
            isFileImporterPresented = true
        } else {
            isPhotosPickerPresented = true
        }
    }

    @MainActor
    private func handlePickedPhotoItem(_ item: PhotosPickerItem) async {
        do {
            if isVideo {
                let picked = try await item.loadTransferable(type: MirageXRPickedVideoFile.self)
                complete(with: picked?.url.path)
            } else {
                let picked = try await item.loadTransferable(type: MirageXRPickedImageFile.self)
                complete(with: picked?.url.path)
            }
        } catch {
            print("[MirageXRMediaPicker] Failed loading picked media: \(error)")
            complete(with: nil)
        }
    }

    private func handleFileImporterCompletion(_ result: Result<[URL], Error>) {
        switch result {
        case .success(let urls):
            guard let url = urls.first else {
                complete(with: nil)
                return
            }

            isCopying = true
            let accessed = url.startAccessingSecurityScopedResource()
            defer {
                if accessed {
                    url.stopAccessingSecurityScopedResource()
                }
            }

            do {
                let copied = try mirageXRCopiedTempURL(from: url, defaultExtension: "wav")
                complete(with: copied.path)
            } catch {
                print("[MirageXRMediaPicker] Failed copying picked audio: \(error)")
                complete(with: nil)
            }

        case .failure(let error):
            print("[MirageXRMediaPicker] File importer failed: \(error)")
            complete(with: nil)
        }
    }

    @MainActor
    private func complete(with path: String?, dismiss: Bool = true) {
        guard !completed else { return }
        completed = true
        isCopying = false
        isPhotosPickerPresented = false
        isFileImporterPresented = false

        var userInfo: [AnyHashable: Any]? = nil
        if let path = path {
            userInfo = ["path": path]
        }
        NotificationCenter.default.post(
            name: MirageXRMediaPickerNotifications.completed,
            object: nil,
            userInfo: userInfo
        )

        if dismiss {
            dismissWindow()
        }
    }
}
