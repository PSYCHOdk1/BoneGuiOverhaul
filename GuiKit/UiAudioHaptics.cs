using System;
using BoneLib;
using Il2CppSLZ.Bonelab;
using UnityEngine;

namespace BoneGuiOverhaul.GuiKit
{
    public static class UiAudioHaptics
    {
        private static AudioSource _cachedAudioSource;
        private static AudioClip _clickClip;
        private static AudioClip _confirmClip;
        private static AudioClip _denyClip;
        private static AudioClip _hoverClip;
        private static bool _searched;

        public static void EnsureClips()
        {
            if (_searched && _clickClip != null)
                return;

            _searched = true;
            try
            {
                var ctrl = UnityEngine.Object.FindObjectOfType<Control_UI_PopUpMenu>();
                if (ctrl != null)
                {
                    if (ctrl.clips_Clicks != null && ctrl.clips_Clicks.Length > 0)
                        _clickClip = ctrl.clips_Clicks[0];
                    if (ctrl.clips_Confirm != null && ctrl.clips_Confirm.Length > 0)
                        _confirmClip = ctrl.clips_Confirm[0];
                    if (ctrl.clips_Deny != null && ctrl.clips_Deny.Length > 0)
                        _denyClip = ctrl.clips_Deny[0];
                    if (ctrl.clips_Hover != null && ctrl.clips_Hover.Length > 0)
                        _hoverClip = ctrl.clips_Hover[0];
                    _cachedAudioSource = ctrl.src_Audio;
                }
            }
            catch { }
        }

        public static void PlayClick()
        {
            PlayClip(_clickClip, 0.55f);
            PulseHaptic(0.015f, 160f, 0.18f);
        }

        public static void PlayConfirm()
        {
            PlayClip(_confirmClip ?? _clickClip, 0.7f);
            PulseHaptic(0.03f, 200f, 0.32f);
        }

        public static void PlayDeny()
        {
            PlayClip(_denyClip ?? _clickClip, 0.65f);
            PulseHaptic(0.04f, 90f, 0.25f);
        }

        public static void PlayHover()
        {
            PlayClip(_hoverClip, 0.25f);
            PulseHaptic(0.008f, 120f, 0.08f);
        }

        private static void PlayClip(AudioClip clip, float volume)
        {
            EnsureClips();
            if (clip == null) return;

            try
            {
                if (_cachedAudioSource != null && _cachedAudioSource.isActiveAndEnabled)
                {
                    _cachedAudioSource.PlayOneShot(clip, volume);
                    return;
                }

                var pos = Player.Head != null ? Player.Head.position : Vector3.zero;
                AudioSource.PlayClipAtPoint(clip, pos, volume);
            }
            catch { }
        }

        private static void PulseHaptic(float duration, float frequency, float amplitude)
        {
            try
            {
                var right = Player.RightController;
                if (right != null)
                    right.HapticAction(0f, duration, frequency, amplitude);
            }
            catch { }
        }
    }
}
