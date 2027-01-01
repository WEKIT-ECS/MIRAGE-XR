using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using LearningExperienceEngine;
using LearningExperienceEngine.NewDataModel;
using UnityEngine;
using UnityEngine.Events;

namespace MirageXR
{
    public class UnityEventVirtualInstructorList : UnityEvent<List<IVirtualInstructor>> { }

    /// <summary>
    /// Manages runtime virtual instructors and routes user input to the most relevant instructor.
    /// </summary>
    public class VirtualInstructorOrchestrator
    {
        
        public UnityEventVirtualInstructorList OnVirtualInstructorsAdded => _onVirtualInstructorsAdded;
        public UnityEventVirtualInstructorList OnVirtualInstructorsRemoved => _onVirtualInstructorsRemoved;

        public event Action<bool> OnInstructorAvailabilityChanged;
        public event Action<bool, bool> OnRealtimeVoiceStateChanged;
        public event Action<RealtimeUiStatus, string> OnRealtimeVoiceStatusChanged;

        private readonly UnityEventVirtualInstructorList _onVirtualInstructorsAdded = new();
        private readonly UnityEventVirtualInstructorList _onVirtualInstructorsRemoved = new();
        private readonly List<IVirtualInstructor> _instructors = new();

        private string _messageQueue = string.Empty;

        public void AddInstructor(IVirtualInstructor instructor)
        {
            if (instructor == null || _instructors.Contains(instructor)) return;

            _instructors.Add(instructor);
            instructor.OnRealtimeStateChanged += HandleInstructorRealtimeStateChanged;
            instructor.OnRealtimeStatusChanged += HandleInstructorRealtimeStatusChanged;
            _onVirtualInstructorsAdded.Invoke(new List<IVirtualInstructor>(_instructors));
            NotifyAvailability();
            OnRealtimeVoiceStateChanged?.Invoke(IsRealtimeSessionActive(), IsRealtimeMuted());
            OnRealtimeVoiceStatusChanged?.Invoke(GetRealtimeStatus(), string.Empty);
        }

        public void RemoveInstructor(IVirtualInstructor instructor)
        {
            if (instructor == null || !_instructors.Contains(instructor)) return;

            instructor.OnRealtimeStateChanged -= HandleInstructorRealtimeStateChanged;
            instructor.OnRealtimeStatusChanged -= HandleInstructorRealtimeStatusChanged;
            if (instructor.IsRealtimeSessionActive)
            {
                instructor.StopRealtimeVoiceAsync(true).Forget();
            }

            _instructors.Remove(instructor);
            _onVirtualInstructorsRemoved.Invoke(new List<IVirtualInstructor>(_instructors));
            NotifyAvailability();
            OnRealtimeVoiceStateChanged?.Invoke(IsRealtimeSessionActive(), IsRealtimeMuted());
            OnRealtimeVoiceStatusChanged?.Invoke(GetRealtimeStatus(), string.Empty);
        }

        public bool IsVirtualInstructorInList() => _instructors.Count > 0;

        public void AddToNextMessage(string message)
        {
            if (!string.IsNullOrWhiteSpace(message))
            {
                _messageQueue += $" {message} ";
            }
        }

        public async Task<AudioClip> AskInstructorWithAudioQuestion(AudioClip question)
        {
            if (question == null)
            {
                return null;
            }

            var instructor = DetermineVirtualInstructor();
            if (instructor == null)
            {
                return null;
            }

            var clip = await instructor.AskVirtualInstructorAudio(question);
            if (clip != null)
            {
                instructor.PlayAudio(clip); 
            }
            return clip;
        }
        
        public async Task<AudioClip> AskInstructorWithStringQuestion(string question)
        {
            var instructor = DetermineVirtualInstructor();
            if (instructor == null) return null;

            var clip = await instructor.AskVirtualInstructorString(question);
            instructor.PlayAudio(clip);
            return clip;
        }

        public async UniTask InjectPromptAsync(string prompt, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(prompt))
            {
                return;
            }

            var instructor = DetermineVirtualInstructor();
            if (instructor == null)
            {
                AddToNextMessage(prompt);
                return;
            }

            await instructor.InjectPromptAsync(prompt, ct);
        }

        public async Task<AudioClip> ConvertTextToSpeechWithInstructor(string message)
        {
            var instructor = DetermineVirtualInstructor();
            if (instructor == null) return null;

            var clip = await instructor.ConvertTextToSpeech(message);
            instructor.PlayAudio(clip);
            return clip;
        }

        public IVirtualInstructor GetActiveInstructor() => DetermineVirtualInstructor();

        public bool IsRealtimeVoiceAvailable()
        {
            var instructor = DetermineVirtualInstructor();
            return instructor != null && instructor.SupportsRealtimeVoice;
        }

        public bool IsRealtimeSessionActive()
        {
            var instructor = DetermineVirtualInstructor();
            return instructor != null && instructor.IsRealtimeSessionActive;
        }

        public bool IsRealtimeMuted()
        {
            var instructor = DetermineVirtualInstructor();
            return instructor == null || instructor.IsRealtimeMuted;
        }

        public RealtimeUiStatus GetRealtimeStatus()
        {
            var instructor = DetermineVirtualInstructor();
            return instructor?.RealtimeStatus ?? RealtimeUiStatus.Idle;
        }

        public RealtimeBargeInMode GetBargeInMode()
        {
            var instructor = DetermineVirtualInstructor();
            if (instructor != null) return instructor.BargeInMode;
            return UserSettings.realtimeHandsFreeFullDuplex
                ? RealtimeBargeInMode.HandsFreeFullDuplex
                : RealtimeBargeInMode.EchoProtectedBargeIn;
        }

        public void SetBargeInMode(RealtimeBargeInMode mode)
        {
            UserSettings.realtimeHandsFreeFullDuplex = mode == RealtimeBargeInMode.HandsFreeFullDuplex;
            foreach (var instructor in _instructors)
            {
                if (instructor != null)
                {
                    instructor.BargeInMode = mode;
                }
            }
        }

        public async UniTask<bool> StartOrUnmuteRealtimeAsync(CancellationToken cancellationToken = default)
        {
            var instructor = DetermineVirtualInstructor();
            if (instructor == null || !instructor.SupportsRealtimeVoice) return false;

            if (instructor.IsRealtimeSessionActive)
            {
                instructor.SetRealtimeMuted(false);
                return true;
            }

            return await instructor.StartRealtimeVoiceAsync(true, cancellationToken);
        }

        public void MuteRealtime()
        {
            foreach (var instructor in _instructors)
            {
                if (instructor != null && instructor.IsRealtimeSessionActive)
                {
                    instructor.SetRealtimeMuted(true);
                }
            }
        }

        public async UniTask StopRealtimeAsync(bool immediateFlush = true)
        {
            foreach (var instructor in _instructors)
            {
                if (instructor != null && instructor.IsRealtimeSessionActive)
                {
                    await instructor.StopRealtimeVoiceAsync(immediateFlush);
                }
            }
        }

        public async UniTask InterruptRealtimeAssistantAsync()
        {
            var instructor = DetermineVirtualInstructor();
            if (instructor != null && instructor.IsRealtimeSessionActive)
            {
                await instructor.InterruptRealtimeAssistantAsync();
            }
        }

        public void StopInstructorAudio()
        {
            foreach (var instructor in _instructors)
            {
                instructor?.StopAudio();
            }
        }

        private IVirtualInstructor DetermineVirtualInstructor()
        {
            if (_instructors.Count == 0)
            {
                return null;
            }

            if (_instructors.Count == 1)
                return _instructors[0];

            IVirtualInstructor activeRealtime = null;
            foreach (var instructor in _instructors)
            {
                if (instructor != null && instructor.IsRealtimeSessionActive)
                {
                    activeRealtime = instructor;
                    break;
                }
            }

            if (Camera.main == null)
            {
                Debug.LogWarning("[Orchestrator] No camera available to disambiguate multiple instructors.");
                return activeRealtime ?? _instructors[0];
            }

            var cam = Camera.main;
            IVirtualInstructor closestVisible = null;
            float minVisibleDistance = float.MaxValue;
            IVirtualInstructor closestAny = null;
            float minAnyDistance = float.MaxValue;

            foreach (var instructor in _instructors)
            {
                if (instructor == null) continue;

                try
                {
                    float distance = Vector3.Distance(cam.transform.position, instructor.Position);
                    if (distance < minAnyDistance)
                    {
                        minAnyDistance = distance;
                        closestAny = instructor;
                    }

                    var viewPos = cam.WorldToViewportPoint(instructor.Position);
                    bool isVisible = viewPos.x is >= 0 and <= 1 &&
                                     viewPos.y is >= 0 and <= 1 &&
                                     viewPos.z > 0;

                    if (!isVisible) continue;

                    if (distance < minVisibleDistance)
                    {
                        minVisibleDistance = distance;
                        closestVisible = instructor;
                    }
                }
                catch (Exception e)
                {
                    Debug.LogError($"[Orchestrator] Error while determining instructor visibility: {e.Message}");
                }
            }

            return closestVisible ?? activeRealtime ?? closestAny ?? _instructors[0];
        }

        private void NotifyAvailability()
        {
            OnInstructorAvailabilityChanged?.Invoke(_instructors.Count > 0);
        }

        public void NotifyInstructorUpdated(IVirtualInstructor instructor)
        {
            if (instructor == null || !_instructors.Contains(instructor)) return;

            OnRealtimeVoiceStateChanged?.Invoke(IsRealtimeSessionActive(), IsRealtimeMuted());
            OnRealtimeVoiceStatusChanged?.Invoke(GetRealtimeStatus(), string.Empty);
        }

        private void HandleInstructorRealtimeStateChanged(bool isSessionActive, bool isMuted)
        {
            OnRealtimeVoiceStateChanged?.Invoke(isSessionActive, isMuted);
        }

        private void HandleInstructorRealtimeStatusChanged(RealtimeUiStatus status, string detail)
        {
            OnRealtimeVoiceStatusChanged?.Invoke(status, detail);
        }
    }
}
