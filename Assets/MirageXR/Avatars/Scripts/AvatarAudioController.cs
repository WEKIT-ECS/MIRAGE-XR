using LearningExperienceEngine.NewDataModel;
using UnityEngine;

namespace MirageXR
{
    public class AvatarAudioController : AvatarBaseController
    {
        public AudioSource AudioSource => AvatarRefs != null ? AvatarRefs.AudioSource : null;

        public void PlayAudio(AudioClip clip)
        {
            if (AvatarRefs == null)
            {
                Debug.LogWarning("Could not find avatar references", this);
                return;
            }

            if (AvatarRefs.AudioSource == null)
            {
                Debug.LogWarning("Speaker for avatar is not set and could not be found.", this);
                return;
            }

            var streamingPlayer = AvatarRefs.AudioSource.GetComponent<StreamingAudioPlayer>();
            if (streamingPlayer != null && streamingPlayer.IsStreamingActive)
            {
                streamingPlayer.StopStreaming();
            }

            if (AvatarRefs.AudioSource.isPlaying)
            {
                AvatarRefs.AudioSource.Stop();
            }

            AvatarRefs.AudioSource.PlayOneShot(clip);
        }

        public void StopAudio()
        {
            if (AvatarRefs == null || AvatarRefs.AudioSource == null)
            {
                return;
            }

            var streamingPlayer = AvatarRefs.AudioSource.GetComponent<StreamingAudioPlayer>();
            if (streamingPlayer != null && streamingPlayer.IsStreamingActive)
            {
                streamingPlayer.StopStreaming();
            }

            if (AvatarRefs.AudioSource.isPlaying)
            {
                AvatarRefs.AudioSource.Stop();
            }
        }
    }
}
