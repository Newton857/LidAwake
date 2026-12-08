using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using Microsoft.Win32;

namespace LidAwake
{
    [DataContract]
    public sealed class AppConfig
    {
        [DataMember]
        public uint OriginalLidAc { get; set; }

        [DataMember]
        public uint OriginalLidDc { get; set; }

        [DataMember]
        public bool HasSavedOriginal { get; set; }

        [DataMember]
        public bool GuardActiveLastSession { get; set; }

        [DataMember]
        public string IconTheme { get; set; }

        [DataMember]
        public bool LowBatteryGuardEnabled { get; set; }

        [DataMember]
        public int LowBatteryThreshold { get; set; }

        [DataMember]
        public string GlassBackdropMode { get; set; }

        [DataMember]
        public string GlassTheme { get; set; }

        public AppConfig()
        {
            OriginalLidAc = 1;
            OriginalLidDc = 1;
            HasSavedOriginal = false;
            GuardActiveLastSession = false;
            IconTheme = "Coffee";
            LowBatteryGuardEnabled = true;
            LowBatteryThreshold = 10;
            GlassBackdropMode = "live";
            GlassTheme = "dark";
        }
    }

    public static class ConfigStore
    {
        private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "LidAwake";

        public static string ConfigDirectory
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "LidAwake");
            }
        }

        private static string _configFileName = "config.json";

        public static void UseTestProfile()
        {
            _configFileName = "config-test.json";
        }

        public static string ConfigFilePath
        {
            get { return Path.Combine(ConfigDirectory, _configFileName); }
        }

        public static AppConfig Load()
        {
            try
            {
                if (!File.Exists(ConfigFilePath))
                {
                    return new AppConfig();
                }

                using (var stream = File.OpenRead(ConfigFilePath))
                {
                    var serializer = new DataContractJsonSerializer(typeof(AppConfig));
                    var loaded = serializer.ReadObject(stream) as AppConfig;
                    if (loaded == null)
                    {
                        return new AppConfig();
                    }

                    if (string.IsNullOrEmpty(loaded.IconTheme))
                    {
                        loaded.IconTheme = "Owl";
                    }

                    if (loaded.LowBatteryThreshold <= 0 || loaded.LowBatteryThreshold > 50)
                    {
                        loaded.LowBatteryThreshold = 10;
                    }

                    if (!string.Equals(loaded.GlassBackdropMode, "wallpaper", StringComparison.OrdinalIgnoreCase))
                    {
                        loaded.GlassBackdropMode = "live";
                    }
                    else
                    {
                        loaded.GlassBackdropMode = "wallpaper";
                    }

                    if (!string.Equals(loaded.GlassTheme, "light", StringComparison.OrdinalIgnoreCase))
                    {
                        loaded.GlassTheme = "dark";
                    }
                    else
                    {
                        loaded.GlassTheme = "light";
                    }

                    return loaded;
                }
            }
            catch
            {
                return new AppConfig();
            }
        }

        public static void Save(AppConfig config)
        {
            if (config == null)
            {
                return;
            }

            try
            {
                if (!Directory.Exists(ConfigDirectory))
                {
                    Directory.CreateDirectory(ConfigDirectory);
                }

                var tempPath = ConfigFilePath + ".tmp";
                using (var stream = File.Create(tempPath))
                {
                    var serializer = new DataContractJsonSerializer(typeof(AppConfig));
                    serializer.WriteObject(stream, config);
                }

                if (File.Exists(ConfigFilePath))
                {
                    File.Delete(ConfigFilePath);
                }

                File.Move(tempPath, ConfigFilePath);
            }
            catch
            {
                // Ignore transient file I/O errors to avoid crashing the tray app.
            }
        }

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, false))
                {
                    if (key == null)
                    {
                        return false;
                    }

                    var value = key.GetValue(RunValueName) as string;
                    return !string.IsNullOrWhiteSpace(value);
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool SetAutoStart(bool enable, string exePath)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, true)
                    ?? Registry.CurrentUser.CreateSubKey(RunRegistryPath, true))
                {
                    if (key == null)
                    {
                        return false;
                    }

                    if (enable)
                    {
                        key.SetValue(RunValueName, "\"" + exePath + "\" --startup", RegistryValueKind.String);
                    }
                    else
                    {
                        key.DeleteValue(RunValueName, false);
                    }

                    return true;
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
