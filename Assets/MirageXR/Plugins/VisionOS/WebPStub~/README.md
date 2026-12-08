# WebP.VisionOSStub

Minimal compile-time stub matching `com.netpyoung.webp` (`WebP.Error` and `WebP.Texture2DExt`) for **visionOS** player builds.

## Why this exists

`com.netpyoung.webp` (`unity.webp`) excludes `VisionOS` in its `WebP.asmdef` and ships no visionOS `libwebp` binary, whereas `com.arloopa.unitysplats` (`Gsplat.asmdef`, `overrideReferences: false`) unconditionally imports `using WebP;` in `PlayCanvasSogReader.cs`. On visionOS, MIRAGE-XR uses `.spz` Digital Twins via native RealityKit (`GaussianSplatComponent`) and never invokes `.sog` WebP decoding.

`WebP.VisionOSStub.dll` is configured via its `.meta` to be enabled **only on VisionOS** and excluded on Editor, iOS, Android, macOS, Windows, Linux, and WebGL so real `com.netpyoung.webp` remains active on every other platform.

## Rebuilding

```bash
UNITY_SCRIPTING="/Applications/Unity/Hub/Editor/6000.3.29f1/Unity.app/Contents/Resources/Scripting"
"$UNITY_SCRIPTING/NetCoreRuntime/dotnet" exec "$UNITY_SCRIPTING/DotNetSdkRoslyn/csc.dll" \
  -target:library -deterministic -optimize+ -nostdlib -noconfig \
  -r:"$UNITY_SCRIPTING/UnityReferenceAssemblies/unity-4.8-api/mscorlib.dll" \
  -r:"$UNITY_SCRIPTING/UnityReferenceAssemblies/unity-4.8-api/Facades/netstandard.dll" \
  -out:Assets/MirageXR/Plugins/VisionOS/WebP.VisionOSStub.dll \
  Assets/MirageXR/Plugins/VisionOS/WebPStub~/WebP.VisionOSStub.cs
```
