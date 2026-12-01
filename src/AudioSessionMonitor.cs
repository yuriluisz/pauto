using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Pauto
{
    internal sealed class AudioSessionInfo
    {
        public int ProcessId { get; private set; }
        public string ProcessName { get; private set; }
        public float PeakValue { get; private set; }
        public bool IsActive { get; private set; }
        public bool IsEmittingAudio { get; private set; }
        public bool MatchesCustomApp { get; private set; }

        public AudioSessionInfo(
            int processId,
            string processName,
            float peakValue,
            bool isActive,
            bool isEmittingAudio,
            bool matchesCustomApp)
        {
            ProcessId = processId;
            ProcessName = processName;
            PeakValue = peakValue;
            IsActive = isActive;
            IsEmittingAudio = isEmittingAudio;
            MatchesCustomApp = matchesCustomApp;
        }
    }

    internal sealed class AudioSessionMonitor : IDisposable
    {
        private const float AudioPeakThreshold = 0.001f;
        private const uint DeviceStateActive = 0x00000001;
        private const int AudioSessionStateActive = 1;

        private readonly Dictionary<int, string> _processNameCache = new Dictionary<int, string>();
        private IMMDeviceEnumerator _enumerator;
        private bool _disposed;

        public AudioSessionMonitor()
        {
            try
            {
                _enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorComObject());
            }
            catch (Exception)
            {
                _enumerator = null;
            }
        }

        public bool IsAnyCustomAppPlaying(ICollection<string> customApps, out string activeAppName)
        {
            activeAppName = null;
            if (_disposed || _enumerator == null || customApps == null || customApps.Count == 0)
            {
                return false;
            }

            List<AudioSessionInfo> sessions = GetAudioSessionsInternal(customApps, true);
            for (int i = 0; i < sessions.Count; i++)
            {
                AudioSessionInfo s = sessions[i];
                if (s.MatchesCustomApp && s.IsEmittingAudio)
                {
                    activeAppName = s.ProcessName;
                    return true;
                }
            }

            return false;
        }

        public List<AudioSessionInfo> GetAudioSessions(ICollection<string> customApps)
        {
            if (_disposed || _enumerator == null)
            {
                return new List<AudioSessionInfo>();
            }

            return GetAudioSessionsInternal(customApps, false);
        }

        private List<AudioSessionInfo> GetAudioSessionsInternal(ICollection<string> customApps, bool onlyMatched)
        {
            var results = new List<AudioSessionInfo>();
            var seenPids = new HashSet<int>();

            IMMDeviceCollection devices = null;
            try
            {
                int hr = _enumerator.EnumAudioEndpoints(EDataFlow.eRender, DeviceStateActive, out devices);
                if (hr != 0 || devices == null)
                {
                    return results;
                }

                uint deviceCount;
                if (devices.GetCount(out deviceCount) != 0)
                {
                    return results;
                }

                Guid iidSessionManager2 = typeof(IAudioSessionManager2).GUID;

                for (uint d = 0; d < deviceCount; d++)
                {
                    IMMDevice device = null;
                    object managerObj = null;
                    IAudioSessionManager2 sessionManager = null;
                    IAudioSessionEnumerator sessionEnum = null;

                    try
                    {
                        if (devices.Item(d, out device) != 0 || device == null)
                        {
                            continue;
                        }

                        if (device.Activate(ref iidSessionManager2, ClsCtx.All, IntPtr.Zero, out managerObj) != 0 || managerObj == null)
                        {
                            continue;
                        }

                        sessionManager = managerObj as IAudioSessionManager2;
                        if (sessionManager == null)
                        {
                            continue;
                        }

                        if (sessionManager.GetSessionEnumerator(out sessionEnum) != 0 || sessionEnum == null)
                        {
                            continue;
                        }

                        int sessionCount;
                        if (sessionEnum.GetCount(out sessionCount) != 0)
                        {
                            continue;
                        }

                        for (int i = 0; i < sessionCount; i++)
                        {
                            IAudioSessionControl control = null;
                            try
                            {
                                if (sessionEnum.GetSession(i, out control) != 0 || control == null)
                                {
                                    continue;
                                }

                                IAudioSessionControl2 control2 = control as IAudioSessionControl2;
                                if (control2 == null)
                                {
                                    continue;
                                }

                                if (control2.IsSystemSoundsSession() == 0)
                                {
                                    continue;
                                }

                                uint pidRaw;
                                if (control2.GetProcessId(out pidRaw) != 0 || pidRaw == 0)
                                {
                                    continue;
                                }

                                int pid = (int)pidRaw;
                                seenPids.Add(pid);

                                string processName = ResolveProcessName(pid);
                                if (string.IsNullOrEmpty(processName))
                                {
                                    continue;
                                }

                                if (SessionClassifier.Classify(processName) == SessionKind.Spotifast)
                                {
                                    continue;
                                }

                                bool matches = SessionClassifier.MatchesCustomApp(processName, customApps);
                                if (onlyMatched && !matches)
                                {
                                    continue;
                                }

                                int state;
                                bool isActive = control.GetState(out state) == 0 && state == AudioSessionStateActive;

                                float peak = 0f;
                                if (isActive)
                                {
                                    IAudioMeterInformation meter = control as IAudioMeterInformation;
                                    if (meter != null)
                                    {
                                        float rawPeak;
                                        if (meter.GetPeakValue(out rawPeak) == 0)
                                        {
                                            peak = rawPeak;
                                        }
                                    }
                                }

                                bool emitting = isActive && peak > AudioPeakThreshold;
                                results.Add(new AudioSessionInfo(pid, processName, peak, isActive, emitting, matches));
                            }
                            catch (COMException)
                            {
                            }
                            finally
                            {
                                ReleaseCom(control);
                            }
                        }
                    }
                    catch (COMException)
                    {
                    }
                    finally
                    {
                        ReleaseCom(sessionEnum);
                        ReleaseCom(sessionManager);
                        ReleaseCom(device);
                    }
                }
            }
            catch (COMException)
            {
            }
            finally
            {
                ReleaseCom(devices);
            }

            PruneProcessCache(seenPids);
            return results;
        }

        private string ResolveProcessName(int pid)
        {
            string cached;
            if (_processNameCache.TryGetValue(pid, out cached))
            {
                return cached;
            }

            try
            {
                using (Process proc = Process.GetProcessById(pid))
                {
                    string name = proc.ProcessName ?? string.Empty;
                    _processNameCache[pid] = name;
                    return name;
                }
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        private void PruneProcessCache(HashSet<int> activePids)
        {
            if (_processNameCache.Count <= 64)
            {
                return;
            }

            var toRemove = new List<int>();
            foreach (KeyValuePair<int, string> pair in _processNameCache)
            {
                if (!activePids.Contains(pair.Key))
                {
                    toRemove.Add(pair.Key);
                }
            }

            for (int i = 0; i < toRemove.Count; i++)
            {
                _processNameCache.Remove(toRemove[i]);
            }
        }

        private static void ReleaseCom(object obj)
        {
            if (obj != null && Marshal.IsComObject(obj))
            {
                try
                {
                    Marshal.ReleaseComObject(obj);
                }
                catch (Exception)
                {
                }
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            ReleaseCom(_enumerator);
            _enumerator = null;
            _processNameCache.Clear();
        }

        private enum EDataFlow
        {
            eRender = 0,
            eCapture = 1,
            eAll = 2
        }

        private enum ERole
        {
            eConsole = 0,
            eMultimedia = 1,
            eCommunications = 2
        }

        [Flags]
        private enum ClsCtx : uint
        {
            InprocServer = 0x1,
            InprocHandler = 0x2,
            LocalServer = 0x4,
            RemoteServer = 0x10,
            All = InprocServer | InprocHandler | LocalServer | RemoteServer
        }

        [ComImport]
        [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorComObject
        {
        }

        [ComImport]
        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig]
            int EnumAudioEndpoints(EDataFlow dataFlow, uint dwStateMask, out IMMDeviceCollection ppDevices);

            [PreserveSig]
            int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice ppEndpoint);

            [PreserveSig]
            int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);

            [PreserveSig]
            int RegisterEndpointNotificationCallback(IntPtr pClient);

            [PreserveSig]
            int UnregisterEndpointNotificationCallback(IntPtr pClient);
        }

        [ComImport]
        [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceCollection
        {
            [PreserveSig]
            int GetCount(out uint pcDevices);

            [PreserveSig]
            int Item(uint nDevice, out IMMDevice ppDevice);
        }

        [ComImport]
        [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig]
            int Activate(ref Guid iid, ClsCtx dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);

            [PreserveSig]
            int OpenPropertyStore(uint stgmAccess, out IntPtr ppProperties);

            [PreserveSig]
            int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);

            [PreserveSig]
            int GetState(out uint pdwState);
        }

        [ComImport]
        [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionManager2
        {
            [PreserveSig]
            int GetAudioSessionControl(IntPtr audioSessionGuid, uint streamFlags, out IntPtr sessionControl);

            [PreserveSig]
            int GetSimpleAudioVolume(IntPtr audioSessionGuid, uint streamFlags, out IntPtr audioVolume);

            [PreserveSig]
            int GetSessionEnumerator(out IAudioSessionEnumerator sessionEnum);

            [PreserveSig]
            int RegisterSessionNotification(IntPtr sessionNotification);

            [PreserveSig]
            int UnregisterSessionNotification(IntPtr sessionNotification);

            [PreserveSig]
            int RegisterDuckNotification([MarshalAs(UnmanagedType.LPWStr)] string sessionId, IntPtr duckNotification);

            [PreserveSig]
            int UnregisterDuckNotification(IntPtr duckNotification);
        }

        [ComImport]
        [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionEnumerator
        {
            [PreserveSig]
            int GetCount(out int sessionCount);

            [PreserveSig]
            int GetSession(int sessionCount, out IAudioSessionControl session);
        }

        [ComImport]
        [Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl
        {
            [PreserveSig]
            int GetState(out int state);

            [PreserveSig]
            int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string displayName);

            [PreserveSig]
            int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string displayName, ref Guid eventContext);

            [PreserveSig]
            int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string iconPath);

            [PreserveSig]
            int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string iconPath, ref Guid eventContext);

            [PreserveSig]
            int GetGroupingParam(out Guid groupingId);

            [PreserveSig]
            int SetGroupingParam(ref Guid groupingId, ref Guid eventContext);

            [PreserveSig]
            int RegisterAudioSessionNotification(IntPtr client);

            [PreserveSig]
            int UnregisterAudioSessionNotification(IntPtr client);
        }

        [ComImport]
        [Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl2
        {
            // IAudioSessionControl methods (inherited vtable slots)
            [PreserveSig]
            int GetState(out int state);

            [PreserveSig]
            int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string displayName);

            [PreserveSig]
            int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string displayName, ref Guid eventContext);

            [PreserveSig]
            int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string iconPath);

            [PreserveSig]
            int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string iconPath, ref Guid eventContext);

            [PreserveSig]
            int GetGroupingParam(out Guid groupingId);

            [PreserveSig]
            int SetGroupingParam(ref Guid groupingId, ref Guid eventContext);

            [PreserveSig]
            int RegisterAudioSessionNotification(IntPtr client);

            [PreserveSig]
            int UnregisterAudioSessionNotification(IntPtr client);

            // IAudioSessionControl2 methods
            [PreserveSig]
            int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string retVal);

            [PreserveSig]
            int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string retVal);

            [PreserveSig]
            int GetProcessId(out uint retVal);

            [PreserveSig]
            int IsSystemSoundsSession();

            [PreserveSig]
            int SetDuckingPreference(bool optOut);
        }

        [ComImport]
        [Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioMeterInformation
        {
            [PreserveSig]
            int GetPeakValue(out float pfPeak);

            [PreserveSig]
            int GetMeteringChannelCount(out uint pnChannelCount);

            [PreserveSig]
            int GetChannelsPeakValues(uint u32ChannelCount, [Out, MarshalAs(UnmanagedType.LPArray)] float[] afPeakValues);

            [PreserveSig]
            int QueryHardwareSupport(out uint pdwHardwareSupportMask);
        }
    }
}
