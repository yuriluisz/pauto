using System;
using System.Collections.Generic;

namespace Pauto
{
    public enum SessionKind
    {
        Other,
        Browser,
        Spotifast,
        CustomApp
    }

    public enum PlaybackAction
    {
        None,
        PauseSpotifast,
        ScheduleResume,
        CancelPendingResume,
        ResumeSpotifast
    }

    public static class SessionClassifier
    {
        private static readonly char[] TokenSeparators = new char[] { '\\', '/', '.', '_', '-', '!', ' ', ':' };

        private static readonly HashSet<string> BrowserTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "chrome",
            "chromium",
            "msedge",
            "microsoftedge",
            "brave",
            "opera",
            "operagx",
            "operastable",
            "firefox",
            "vivaldi",
            "zen",
            "arc",
            "waterfox",
            "floorp",
            "thorium",
            "librewolf",
            "308046b0af4a39cb"
        };

        public static SessionKind Classify(string appUserModelId)
        {
            return Classify(appUserModelId, null);
        }

        public static SessionKind Classify(string appUserModelId, ICollection<string> customApps)
        {
            if (string.IsNullOrWhiteSpace(appUserModelId))
            {
                return SessionKind.Other;
            }

            if (appUserModelId.IndexOf("spotifast", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return SessionKind.Spotifast;
            }

            string[] tokens = appUserModelId.Split(TokenSeparators, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < tokens.Length; i++)
            {
                if (BrowserTokens.Contains(tokens[i]))
                {
                    return SessionKind.Browser;
                }
            }

            if (MatchesCustomApp(appUserModelId, customApps))
            {
                return SessionKind.CustomApp;
            }

            return SessionKind.Other;
        }

        public static string NormalizeProcessName(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            string trimmed = value.Trim().Trim('"');
            int lastSlash = Math.Max(trimmed.LastIndexOf('\\'), trimmed.LastIndexOf('/'));
            if (lastSlash >= 0 && lastSlash < trimmed.Length - 1)
            {
                trimmed = trimmed.Substring(lastSlash + 1);
            }

            if (trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed.Substring(0, trimmed.Length - 4);
            }

            return trimmed.Trim();
        }

        public static bool MatchesCustomApp(string processNameOrId, ICollection<string> customApps)
        {
            if (string.IsNullOrWhiteSpace(processNameOrId) || customApps == null || customApps.Count == 0)
            {
                return false;
            }

            string normalizedTarget = NormalizeProcessName(processNameOrId);
            if (string.IsNullOrEmpty(normalizedTarget))
            {
                return false;
            }

            foreach (string rawEntry in customApps)
            {
                string entry = NormalizeProcessName(rawEntry);
                if (string.IsNullOrEmpty(entry))
                {
                    continue;
                }

                if (string.Equals(normalizedTarget, entry, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                // Also handle AUMIDs like "Vendor.App_hash!Resolve"
                int bangIndex = normalizedTarget.LastIndexOf('!');
                if (bangIndex >= 0 && bangIndex < normalizedTarget.Length - 1)
                {
                    string afterBang = normalizedTarget.Substring(bangIndex + 1).Trim();
                    if (string.Equals(afterBang, entry, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }

    public sealed class AutoPauseController
    {
        public const int ResumeDebounceMs = 350;

        private bool _wasBrowserPlaying;
        private bool _awaitingPauseConfirmation;

        public bool Enabled { get; private set; }
        public bool PausedByUs { get; private set; }
        public bool ResumePending { get; private set; }

        public AutoPauseController()
        {
            Enabled = true;
        }

        public PlaybackAction Update(bool anyBrowserPlaying, bool spotifastPlaying, bool spotifastExists)
        {
            return Update(anyBrowserPlaying, spotifastPlaying, spotifastExists, true);
        }

        public PlaybackAction Update(bool anyBrowserPlaying, bool spotifastPlaying, bool spotifastExists, bool allowAutoResume)
        {
            bool prevBrowserPlaying = _wasBrowserPlaying;
            _wasBrowserPlaying = anyBrowserPlaying;

            if (!Enabled)
            {
                return PlaybackAction.None;
            }

            if (_awaitingPauseConfirmation && !spotifastPlaying)
            {
                _awaitingPauseConfirmation = false;
            }

            if (!prevBrowserPlaying && anyBrowserPlaying)
            {
                bool wasPending = ResumePending;
                ResumePending = false;

                if (spotifastExists && spotifastPlaying)
                {
                    return PlaybackAction.PauseSpotifast;
                }

                if (wasPending)
                {
                    return PlaybackAction.CancelPendingResume;
                }

                return PlaybackAction.None;
            }

            if (prevBrowserPlaying && anyBrowserPlaying)
            {
                if (PausedByUs && !_awaitingPauseConfirmation && spotifastPlaying)
                {
                    PausedByUs = false;
                }

                return PlaybackAction.None;
            }

            if (prevBrowserPlaying && !anyBrowserPlaying)
            {
                if (!PausedByUs)
                {
                    return PlaybackAction.None;
                }

                if (!allowAutoResume)
                {
                    PausedByUs = false;
                    _awaitingPauseConfirmation = false;
                    return PlaybackAction.None;
                }

                if (!spotifastExists || (!_awaitingPauseConfirmation && spotifastPlaying))
                {
                    PausedByUs = false;
                    _awaitingPauseConfirmation = false;
                    return PlaybackAction.None;
                }

                ResumePending = true;
                return PlaybackAction.ScheduleResume;
            }

            if (ResumePending && (!spotifastExists || (!_awaitingPauseConfirmation && spotifastPlaying)))
            {
                ResumePending = false;
                PausedByUs = false;
                _awaitingPauseConfirmation = false;
                return PlaybackAction.CancelPendingResume;
            }

            return PlaybackAction.None;
        }

        public PlaybackAction OnResumeTimerElapsed(bool anyBrowserPlaying, bool spotifastPlaying, bool spotifastExists)
        {
            _wasBrowserPlaying = anyBrowserPlaying;
            ResumePending = false;
            _awaitingPauseConfirmation = false;

            if (!Enabled || !PausedByUs)
            {
                PausedByUs = false;
                return PlaybackAction.None;
            }

            PausedByUs = false;

            if (!anyBrowserPlaying && spotifastExists && !spotifastPlaying)
            {
                return PlaybackAction.ResumeSpotifast;
            }

            return PlaybackAction.None;
        }

        public void NotifyPauseSucceeded(bool spotifastStillPlaying = true)
        {
            PausedByUs = true;
            _awaitingPauseConfirmation = spotifastStillPlaying;
        }

        public void NotifyPauseFailed()
        {
            PausedByUs = false;
            _awaitingPauseConfirmation = false;
        }

        public void NotifyResumeCompleted()
        {
            PausedByUs = false;
            ResumePending = false;
            _awaitingPauseConfirmation = false;
        }

        public PlaybackAction SetEnabled(bool enabled)
        {
            Enabled = enabled;
            if (!enabled)
            {
                bool wasPending = ResumePending;
                PausedByUs = false;
                ResumePending = false;
                _awaitingPauseConfirmation = false;
                return wasPending ? PlaybackAction.CancelPendingResume : PlaybackAction.None;
            }

            return PlaybackAction.None;
        }
    }
}
