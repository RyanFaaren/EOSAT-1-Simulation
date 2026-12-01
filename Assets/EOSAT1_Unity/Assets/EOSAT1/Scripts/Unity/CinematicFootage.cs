// EOSAT-1 VR - real launch footage at the start of the F6 film: the first seconds of a video clip,
// full screen on the laptop (a big cinema screen in front of you in the headset), with its own
// sound, fading into the film's countdown.
//
// The clip: NASA's "Rocket Launch, Cape Canaveral" (Pixabay, uploaded by NASA-Imagery, free under
// the Pixabay Content License): https://pixabay.com/videos/rocket-launch-cape-caneveral-nasa-232/
// Download it there (the green Download button), rename the file EosatLaunchFootage.mp4 and put it
// in Assets/EOSAT1/Resources/. Or drag any clip onto Cinematic's "Launch Footage" slot. With no clip
// the film simply starts with the countdown, as before.
using UnityEngine;
using UnityEngine.Video;

namespace Eosat1
{
    public sealed class CinematicFootage
    {
        GameObject host;
        VideoPlayer player;
        RenderTexture target;
        bool failed;

        public Texture Texture { get { return target; } }
        public bool Ready { get { return player != null && player.isPrepared; } }
        public bool Failed { get { return failed; } }

        /// <summary>The clip from the Resources folder, or null.</summary>
        public static VideoClip FindClip()
        {
            return Resources.Load<VideoClip>("EosatLaunchFootage");
        }

        public void Start(GameObject owner, VideoClip clip)
        {
            host = new GameObject("Film footage");
            target = new RenderTexture(1920, 1080, 0) { name = "EOSAT1 Film Footage" };
            player = host.AddComponent<VideoPlayer>();
            player.playOnAwake = false;
            player.isLooping = false;
            player.source = VideoSource.VideoClip;
            player.clip = clip;
            player.renderMode = VideoRenderMode.RenderTexture;
            player.targetTexture = target;
            player.aspectRatio = VideoAspectRatio.FitInside;
            player.audioOutputMode = VideoAudioOutputMode.Direct;
            player.skipOnDrop = true;
            player.errorReceived += (p, msg) => { failed = true; Debug.LogWarning("EOSAT-1 film: the launch footage didn't play (" + msg + ")"); };
            player.Prepare();
        }

        public void Play()
        {
            if (player == null) return;
            player.time = 0.0;
            player.Play();
        }

        public void Volume(float v)
        {
            if (player == null) return;
            for (ushort i = 0; i < player.audioTrackCount; i++) player.SetDirectAudioVolume(i, Mathf.Clamp01(v));
        }

        public void Destroy()
        {
            if (player != null) player.Stop();
            if (host != null) Object.Destroy(host);
            if (target != null) { target.Release(); Object.Destroy(target); }
            player = null;
            host = null;
            target = null;
        }
    }
}
