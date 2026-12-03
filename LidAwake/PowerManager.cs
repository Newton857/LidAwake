using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LidAwake
{
    public sealed class PowerManager : IDisposable
    {
        private static readonly Guid GUID_SUB_BUTTONS = new Guid("4f971e89-eebd-4455-a8de-9e59040e7347");
        private static readonly Guid GUID_LIDACTION = new Guid("5ca83367-6e45-459f-a27b-476b1d01c936");

        private const uint ERROR_SUCCESS = 0;
        private const uint ERROR_ACCESS_DENIED = 5;
        private const uint POWER_REQUEST_CONTEXT_VERSION = 0;
        private const uint POWER_REQUEST_CONTEXT_SIMPLE_STRING = 0x00000001;

        private const uint ES_SYSTEM_REQUIRED = 0x00000001;
        private const uint ES_DISPLAY_REQUIRED = 0x00000002;
        private const uint ES_CONTINUOUS = 0x80000000;

        private enum POWER_REQUEST_TYPE
        {
            PowerRequestDisplayRequired = 0,
            PowerRequestSystemRequired = 1,
            PowerRequestAwayModeRequired = 2,
            PowerRequestExecutionRequired = 3
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct REASON_CONTEXT
        {
            public uint Version;
            public uint Flags;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string SimpleReasonString;
        }

        [DllImport("powrprof.dll")]
        private static extern uint PowerGetActiveScheme(IntPtr UserRootPowerKey, out IntPtr ActivePolicyGuid);

        [DllImport("powrprof.dll")]
        private static extern uint PowerReadACValueIndex(
            IntPtr RootPowerKey,
            ref Guid SchemeGuid,
            ref Guid SubGroupOfPowerSettingsGuid,
            ref Guid PowerSettingGuid,
            out uint AcValueIndex);

        [DllImport("powrprof.dll")]
        private static extern uint PowerReadDCValueIndex(
            IntPtr RootPowerKey,
            ref Guid SchemeGuid,
            ref Guid SubGroupOfPowerSettingsGuid,
            ref Guid PowerSettingGuid,
            out uint DcValueIndex);

        [DllImport("powrprof.dll")]
        private static extern uint PowerWriteACValueIndex(
            IntPtr RootPowerKey,
            ref Guid SchemeGuid,
            ref Guid SubGroupOfPowerSettingsGuid,
            ref Guid PowerSettingGuid,
            uint AcValueIndex);

        [DllImport("powrprof.dll")]
        private static extern uint PowerWriteDCValueIndex(
            IntPtr RootPowerKey,
            ref Guid SchemeGuid,
            ref Guid SubGroupOfPowerSettingsGuid,
            ref Guid PowerSettingGuid,
            uint DcValueIndex);

        [DllImport("powrprof.dll")]
        private static extern uint PowerSetActiveScheme(IntPtr UserRootPowerKey, ref Guid SchemeGuid);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr hMem);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr PowerCreateRequest(ref REASON_CONTEXT Context);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PowerSetRequest(IntPtr PowerRequest, POWER_REQUEST_TYPE RequestType);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PowerClearRequest(IntPtr PowerRequest, POWER_REQUEST_TYPE RequestType);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll")]
        private static extern uint SetThreadExecutionState(uint esFlags);

        private IntPtr _powerRequestHandle = IntPtr.Zero;

        public bool IsGuardEnabled { get; private set; }
        public bool IsBlackoutActive { get; private set; }
        public bool HasSystemRequest { get; private set; }
        public bool HasExecutionRequest { get; private set; }
        public bool HasDisplayRequest { get; private set; }
        public bool HasThreadExecutionState { get; private set; }

        public bool TryGetActiveSchemeGuid(out Guid schemeGuid)
        {
            schemeGuid = Guid.Empty;
            IntPtr ptr = IntPtr.Zero;
            try
            {
                uint res = PowerGetActiveScheme(IntPtr.Zero, out ptr);
                if (res != ERROR_SUCCESS || ptr == IntPtr.Zero)
                {
                    return false;
                }

                schemeGuid = (Guid)Marshal.PtrToStructure(ptr, typeof(Guid));
                return true;
            }
            finally
            {
                if (ptr != IntPtr.Zero)
                {
                    LocalFree(ptr);
                }
            }
        }

        public bool GetLidAction(out uint ac, out uint dc)
        {
            ac = 1;
            dc = 1;
            Guid scheme;
            if (!TryGetActiveSchemeGuid(out scheme))
            {
                return false;
            }

            Guid sub = GUID_SUB_BUTTONS;
            Guid setting = GUID_LIDACTION;

            uint rAc = PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, out ac);
            uint rDc = PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, out dc);
            return rAc == ERROR_SUCCESS && rDc == ERROR_SUCCESS;
        }

        public bool SetLidAction(uint ac, uint dc, out string error)
        {
            error = null;
            Guid scheme;
            if (!TryGetActiveSchemeGuid(out scheme))
            {
                error = "无法读取当前活动电源方案 GUID。";
                return false;
            }

            Guid sub = GUID_SUB_BUTTONS;
            Guid setting = GUID_LIDACTION;

            uint rAc = PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, ac);
            uint rDc = PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, dc);

            if (rAc == ERROR_ACCESS_DENIED || rDc == ERROR_ACCESS_DENIED)
            {
                return TrySetLidActionElevated(scheme, ac, dc, out error);
            }

            if (rAc != ERROR_SUCCESS || rDc != ERROR_SUCCESS)
            {
                error = string.Format("写入合盖策略失败 (AC={0}, DC={1})。", rAc, rDc);
                return false;
            }

            uint rActive = PowerSetActiveScheme(IntPtr.Zero, ref scheme);
            if (rActive == ERROR_ACCESS_DENIED)
            {
                return TrySetLidActionElevated(scheme, ac, dc, out error);
            }

            if (rActive != ERROR_SUCCESS)
            {
                error = string.Format("应用电源方案失败 ({0})。", rActive);
                return false;
            }

            return true;
        }

        private bool TrySetLidActionElevated(Guid scheme, uint ac, uint dc, out string error)
        {
            error = null;
            try
            {
                string schemeStr = scheme.ToString("D");
                string args = string.Format(
                    "/c powercfg /setacvalueindex {0} SUB_BUTTONS LIDACTION {1} && powercfg /setdcvalueindex {0} SUB_BUTTONS LIDACTION {2} && powercfg /setactive {0}",
                    schemeStr,
                    ac,
                    dc);

                var psi = new ProcessStartInfo("cmd.exe", args)
                {
                    Verb = "runas",
                    UseShellExecute = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };

                using (var proc = Process.Start(psi))
                {
                    if (proc == null)
                    {
                        error = "无法启动提权设置进程。";
                        return false;
                    }

                    proc.WaitForExit(10000);
                    if (proc.ExitCode != 0)
                    {
                        error = "提权修改合盖策略失败，退出码: " + proc.ExitCode;
                        return false;
                    }
                }

                uint verifyAc, verifyDc;
                if (!GetLidAction(out verifyAc, out verifyDc) || verifyAc != ac || verifyDc != dc)
                {
                    error = "提权命令已执行，但核验合盖策略未生效。";
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                error = "提权设置合盖策略被取消或失败: " + ex.Message;
                return false;
            }
        }

        public bool EnableGuard(AppConfig config, out string error)
        {
            error = null;

            uint currentAc, currentDc;
            if (!GetLidAction(out currentAc, out currentDc))
            {
                error = "无法读取系统当前合盖策略。";
                return false;
            }

            if (!config.HasSavedOriginal)
            {
                // Preserve non-zero user lid behavior before switching to "Do Nothing" (0).
                config.OriginalLidAc = currentAc == 0 ? 1u : currentAc;
                config.OriginalLidDc = currentDc == 0 ? 1u : currentDc;
                config.HasSavedOriginal = true;
            }

            if (currentAc != 0 || currentDc != 0)
            {
                if (!SetLidAction(0, 0, out error))
                {
                    return false;
                }
            }

            if (!AcquireWakeLocks(out error))
            {
                // Roll back lid policy if wake lock could not be acquired.
                string rollbackErr;
                SetLidAction(config.OriginalLidAc, config.OriginalLidDc, out rollbackErr);
                return false;
            }

            IsGuardEnabled = true;
            config.GuardActiveLastSession = true;
            ConfigStore.Save(config);
            return true;
        }

        public bool DisableGuard(AppConfig config, out string error)
        {
            error = null;
            ReleaseWakeLocks();

            uint restoreAc = config != null && config.HasSavedOriginal ? config.OriginalLidAc : 1u;
            uint restoreDc = config != null && config.HasSavedOriginal ? config.OriginalLidDc : 1u;

            bool lidOk = SetLidAction(restoreAc, restoreDc, out error);
            IsGuardEnabled = false;

            if (config != null)
            {
                config.GuardActiveLastSession = false;
                ConfigStore.Save(config);
            }

            return lidOk;
        }

        private bool AcquireWakeLocks(out string error)
        {
            error = null;
            ReleaseWakeLocks();

            var context = new REASON_CONTEXT
            {
                Version = POWER_REQUEST_CONTEXT_VERSION,
                Flags = POWER_REQUEST_CONTEXT_SIMPLE_STRING,
                SimpleReasonString = "LidAwake: Keep background agents running while lid is closed or display is off."
            };

            _powerRequestHandle = PowerCreateRequest(ref context);
            if (_powerRequestHandle == IntPtr.Zero || _powerRequestHandle == new IntPtr(-1))
            {
                _powerRequestHandle = IntPtr.Zero;
                error = "PowerCreateRequest 失败，Win32 错误码: " + Marshal.GetLastWin32Error();
                return false;
            }

            // Intentionally do NOT request PowerRequestDisplayRequired so the screen turns off normally.
            HasSystemRequest = PowerSetRequest(_powerRequestHandle, POWER_REQUEST_TYPE.PowerRequestSystemRequired);
            HasExecutionRequest = PowerSetRequest(_powerRequestHandle, POWER_REQUEST_TYPE.PowerRequestExecutionRequired);

            uint prevState = SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED);
            HasThreadExecutionState = prevState != 0;

            if (!HasSystemRequest && !HasExecutionRequest)
            {
                int err = Marshal.GetLastWin32Error();
                ReleaseWakeLocks();
                error = "PowerSetRequest 失败，Win32 错误码: " + err;
                return false;
            }

            return true;
        }

        public void ReleaseWakeLocks()
        {
            if (_powerRequestHandle != IntPtr.Zero)
            {
                if (HasSystemRequest)
                {
                    PowerClearRequest(_powerRequestHandle, POWER_REQUEST_TYPE.PowerRequestSystemRequired);
                }

                if (HasExecutionRequest)
                {
                    PowerClearRequest(_powerRequestHandle, POWER_REQUEST_TYPE.PowerRequestExecutionRequired);
                }

                if (HasDisplayRequest)
                {
                    PowerClearRequest(_powerRequestHandle, POWER_REQUEST_TYPE.PowerRequestDisplayRequired);
                }

                CloseHandle(_powerRequestHandle);
                _powerRequestHandle = IntPtr.Zero;
            }

            HasSystemRequest = false;
            HasExecutionRequest = false;
            HasDisplayRequest = false;
            IsBlackoutActive = false;

            SetThreadExecutionState(ES_CONTINUOUS);
            HasThreadExecutionState = false;
        }

        public bool EnterBlackoutLock(out string error)
        {
            error = null;
            if (_powerRequestHandle == IntPtr.Zero)
            {
                if (!AcquireWakeLocks(out error))
                {
                    return false;
                }
            }

            if (!HasDisplayRequest)
            {
                HasDisplayRequest = PowerSetRequest(_powerRequestHandle, POWER_REQUEST_TYPE.PowerRequestDisplayRequired);
            }

            SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED);
            IsBlackoutActive = true;
            return true;
        }

        public void ExitBlackoutLock()
        {
            if (IsGuardEnabled)
            {
                if (_powerRequestHandle != IntPtr.Zero && HasDisplayRequest)
                {
                    PowerClearRequest(_powerRequestHandle, POWER_REQUEST_TYPE.PowerRequestDisplayRequired);
                    HasDisplayRequest = false;
                }

                IsBlackoutActive = false;
                SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED);
            }
            else
            {
                ReleaseWakeLocks();
            }
        }

        public static string FormatLidAction(uint action)
        {
            switch (action)
            {
                case 0: return "不操作";
                case 1: return "睡眠";
                case 2: return "休眠";
                case 3: return "关机";
                default: return "未知(" + action + ")";
            }
        }

        public void Dispose()
        {
            ReleaseWakeLocks();
        }
    }
}
