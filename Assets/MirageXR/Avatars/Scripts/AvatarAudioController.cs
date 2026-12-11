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
            }
            else if (AvatarRefs.AudioSource == null)
            {
                Debug.LogWarning("Speaker for avatar is not set and could not be found.", this);
            }

            AvatarRefs.AudioSource.PlayOneShot(clip);
        }
    }
}
