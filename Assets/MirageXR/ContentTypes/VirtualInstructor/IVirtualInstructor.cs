using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using LearningExperienceEngine.NewDataModel;
using UnityEngine;

namespace MirageXR
{
    public enum RealtimeUiStatus
    {
        Idle = 0,
        Connecting = 1,
        Listening = 2,
        Muted = 3,
        Searching = 4,
        Thinking = 5,
        Speaking = 6,
        Interrupted = 7,
        ErrorFallback = 8,
        Disconnected = 9
    }

    /// <summary>
    /// Defines the contract for all virtual instructor components in MirageXR.
    /// 
    /// This interface is used by the VirtualInstructorOrchestrator to interact with instructors in a decoupled way.
    /// It ensures consistency for AI-based input/output handling, regardless of the underlying implementation.
    /// 
    /// Members:
    /// - Position: world position of the instructor (used for camera visibility/distance logic)
    /// - AskVirtualInstructorAudio(): handles audio-based questions and returns AI-generated speech
    /// - AskVirtualInstructorString(): handles text-based questions and returns AI-generated speech
    /// - ConvertTextToSpeech(): converts text directly to speech via TTS
    /// </summary>
    public interface IVirtualInstructor
    {
        Vector3 Position { get; }
        UniTask<AudioClip> AskVirtualInstructorAudio(AudioClip inputAudio);
        UniTask<AudioClip> AskVirtualInstructorString(string question);
        UniTask InjectPromptAsync(string prompt, CancellationToken ct = default);
        UniTask<AudioClip> ConvertTextToSpeech(string message);
        void PlayAudio(AudioClip audioClip);
        void StopAudio();

        bool SupportsRealtimeVoice { get; }
        bool IsRealtimeSessionActive { get; }
        bool IsRealtimeMuted { get; }
        RealtimeUiStatus RealtimeStatus { get; }
        RealtimeBargeInMode BargeInMode { get; set; }

        UniTask<bool> StartRealtimeVoiceAsync(bool startUnmuted = true, CancellationToken cancellationToken = default);
        void SetRealtimeMuted(bool muted);
        UniTask StopRealtimeVoiceAsync(bool immediateFlush = true);
        UniTask InterruptRealtimeAssistantAsync();

        public event Action<AudioClip> OnInstructorResponseAvailable;
        public event Action<string, float> OnInstructorSpokenText;
        public event Action<bool, bool> OnRealtimeStateChanged;
        public event Action<RealtimeUiStatus, string> OnRealtimeStatusChanged;
    }
}
