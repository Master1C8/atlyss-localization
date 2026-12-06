using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using UnityEngine;

namespace VNRevival.Atlyss
{
    internal static class ReleaseUpdater
    {
        internal static void Start(string location, ManualLogSource log)
        {
            if (Application.platform != RuntimePlatform.WindowsPlayer)
                return;

            try
            {
                var languages = Path.GetDirectoryName(location);
                var worker = Path.Combine(languages, "VNRevival.Atlyss.Update.exe");
                if (!File.Exists(worker) || !File.Exists(Path.Combine(languages, "release-update.json"))
                    || !Chainloader.PluginInfos.TryGetValue("org.sallys-workshop.localyssation", out var loader))
                    return;

                var cache = Path.Combine(Paths.BepInExRootPath, "cache", "VNRevival.ATLYSS.Update");
                Directory.CreateDirectory(cache);
                string fingerprint;
                using (var sha = SHA256.Create())
                using (var input = File.OpenRead(worker))
                    fingerprint = BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "");

                var executable = Path.Combine(cache, fingerprint + ".exe");
                if (!File.Exists(executable))
                {
                    var temporary = Path.Combine(cache, Guid.NewGuid() + ".tmp");
                    try
                    {
                        File.Copy(worker, temporary);
                        File.Move(temporary, executable);
                    }
                    finally
                    {
                        File.Delete(temporary);
                    }
                }
                using (var sha = SHA256.Create())
                using (var input = File.OpenRead(executable))
                    if (BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "") != fingerprint)
                        throw new InvalidDataException("The cached updater does not match the installed copy.");

                using (var game = Process.GetCurrentProcess())
                using (Process.Start(new ProcessStartInfo(executable,
                    $"{game.Id} \"{Paths.PluginPath}\" \"{languages}\" \"{Path.GetDirectoryName(loader.Location)}\" \"{Application.dataPath}\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = cache,
                })) { }
            }
            catch (Exception error)
            {
                log.LogWarning("VN Revival updater could not start: " + error.Message);
            }
        }
    }
}
