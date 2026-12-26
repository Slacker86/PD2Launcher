using System.IO;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32;
using PD2Launcherv2.Utils;
using PD2Shared.Logging;
using PD2Shared.Utils;
using static PD2Shared.Logging.LoggingStatic;

namespace PD2Launcherv2
{
    // Similar to SanityChecks yet meant to be run right before launching the game as opposed to during the Launcher startup.
    //
    // LaunchChecks are meant to verify conditions that can easily change between subsequent game launches as opposed to
    // environment-wide conditions that make sense to be checked once.
    //
    // These are merely workarounds for known PD2 bugs and are expected to be removed once fixes have been applied in PD2.
    internal static class LaunchChecks
    {
        private static bool CriticalFailurePrompt(Exception exception, string message)
        {
            L.CallerWarning("User being prompted upon launch check failure...");

            if (MsgBox.Exception(
                exception,
                message + "\n" +
                "\n" +
                "Continue regardless?",
                MessageBoxImage.Error,
                MessageBoxButton.YesNo,
                MessageBoxResult.No) == MessageBoxResult.No)
            {
                return false;
            }

            L.CallerWarning("User ignored launch check failure.");
            return true;
        }

        private static bool CheckD2RegistrySettings()
        {
            // Check whether D2's 'InstallPath' registry value is correct, i.e. it resolves to the expected base D2 directory path.
            // Incorrect 'InstallPath', yet pointing to a valid (existing) directory, will lead PD2 astray resulting in failure to load base MPQs.
            // Offer to remove the registry value if it's deemed incorrect as D2 will always recreate it if it's invalid.

            const string HkcuD2Path = @"Software\Blizzard Entertainment\Diablo II";
            const string InstallPathValueName = "InstallPath";

            L.CallerInformation($"Opening registry key: '{Registry.CurrentUser}\\{HkcuD2Path}'...");

            RegistryKey registryKey;

            try
            {
                registryKey = Registry.CurrentUser.CreateSubKey(HkcuD2Path, writable: true);
            }
            catch (Exception ex)
            {
                L.CallerError(ex, $"{nameof(Registry.CurrentUser.CreateSubKey)}() threw.");

                return CriticalFailurePrompt(
                    ex,
                    $"Unable to access Diablo II registry key: '{Registry.CurrentUser}\\{HkcuD2Path}'.\n" +
                    "\n" +
                    "If unchecked, PD2 might fail to load base MPQs.");
            }

            using (registryKey)
            {
                if (registryKey == null)
                {
                    L.CallerWarning($"Unable to create registry key: '{Registry.CurrentUser}\\{HkcuD2Path}'.");

                    // The key could not be created, which is acceptable as long as it doesn't contain incorrect values.
                    return true;
                }

                object? installPathObject = registryKey.GetValue(InstallPathValueName);

                if (installPathObject == null)
                {
                    L.CallerWarning($"Registry value '{InstallPathValueName}' not found.");

                    // The value does not exist, which is acceptable.
                    return true;
                }

                if (installPathObject is not string installPath)
                {
                    L.CallerWarning($"Registry value '{InstallPathValueName}' cannot be represented as a {typeof(string)}.");

                    // The value is not a valid string, which will be ignored.
                    return true;
                }

                string installPathNormalized;

                try
                {
                    installPathNormalized = Path.TrimEndingDirectorySeparator(Path.GetFullPath(installPath));
                }
                catch (Exception ex)
                {
                    L.CallerError(ex, "Path.GetFullPath() threw.");

                    installPathNormalized = installPath;
                }

                string gameDirPath = Env.GetBaseGameDirPath();

                if (!installPathNormalized.Equals(gameDirPath, StringComparison.OrdinalIgnoreCase))
                {
                    // The path must be valid (pointing to an existing directory), yet incorrect, to trip up PD2.
                    if (Directory.Exists(installPathNormalized))
                    {
                        L.CallerWarning($"Registry value '{InstallPathValueName}' does not match Diablo II's actual path: '{gameDirPath}' != '{installPath}' ('{InstallPathValueName}').");
                        L.CallerDebug("Prompting the user...");

                        if (MsgBox.Warn(
                            $"Diablo II's registry value '{InstallPathValueName}' does not match Diablo II's actual path.\n" +
                            "\n" +
                            "PD2 might fail to load base MPQs.\n" +
                            "\n" +
                            "Attempt to remove the offending value?",
                            MessageBoxButton.YesNo,
                            MessageBoxResult.Yes) == MessageBoxResult.No)
                        {
                            L.CallerWarning("User declined to remove the offending value.");

                            return true;
                        }

                        L.CallerInformation($"Removing '{InstallPathValueName}'...");

                        try
                        {
                            registryKey.DeleteValue(InstallPathValueName);
                        }
                        catch (Exception ex)
                        {
                            L.CallerError(ex, $"{nameof(registryKey.DeleteValue)}() threw.");

                            return CriticalFailurePrompt(
                                ex,
                                $"Unable to remove '{InstallPathValueName}' under '{Registry.CurrentUser}\\{HkcuD2Path}'.\n" +
                                "\n" +
                                "PD2 might fail to load base MPQs.");
                        }

                        return true;
                    }
                    else
                    {
                        L.CallerWarning($"Registry value '{InstallPathValueName}' is an invalid path and will be ignored: '{installPath}'.");

                        return true;
                    }
                }
                else
                {
                    L.CallerInformation($"Registry value '{InstallPathValueName}' matches Diablo II's actual path.");

                    return true;
                }
            }
        }

        private static bool CheckSGD2FreeResJson()
        {
            // Check whether SGD2FreeResolution JSON config file is malformed, in which case -- offer to remove it,
            // otherwise SGD2FreeRes will get stuck in an error loop until resolved.

            const string ConfigFileName = "SGD2FreeResolution.json";
            string configFilePath = Path.Combine(Env.GetCwd(), ConfigFileName);

            L.CallerInformation($"Checking '{configFilePath}'...");

            if (!File.Exists(configFilePath))
            {
                L.CallerWarning("File not found. Bailing out.");
                return true;
            }

            FileStream? configFileStream;

            try
            {
                // Allow subsequently deleting the file if needed w/o having to close the stream first.
                configFileStream = new(configFilePath, FileMode.Open, FileAccess.Read, FileShare.Delete, 4096, FileOptions.SequentialScan);
            }
            catch (Exception ex)
            {
                L.CallerError(ex, $"{nameof(FileStream)}() threw for '{configFilePath}'.");

                return CriticalFailurePrompt(
                    ex,
                    $"Unable to open '{configFilePath}' for reading.\n" +
                    "\n" +
                    "If unchecked, 'SlashGaming Diablo II Free Resolution' might run into an error.");
            }

            using (configFileStream)
            {
                try
                {
                    // Use default JsonDocumentOptions, expecting a standard-compliant JSON with no trailing commas or comments,
                    // similarly to SGD2FreeRes.
                    using JsonDocument jsonDoc = JsonDocument.Parse(configFileStream);

                    L.CallerInformation("File parsed successfully.");

                    return true;
                }
                catch (JsonException jsonEx)
                {
                    L.CallerWarning(jsonEx, $"Failed to parse '{ConfigFileName}'.");
                    L.CallerDebug("Prompting the user...");

                    if (MsgBox.Exception(
                        jsonEx,
                        $"Failed to parse '{ConfigFileName}'.\n" +
                        "\n" +
                        "This will lead to an error in 'SlashGaming Diablo II Free Resolution' until the file has been fixed/removed.\n" +
                        "\n" +
                        "Attempt to remove the offending file now?",
                        MessageBoxImage.Warning,
                        MessageBoxButton.YesNo,
                        MessageBoxResult.Yes) == MessageBoxResult.No)
                    {
                        L.CallerWarning("User declined to remove the offending file.");

                        return true;
                    }

                    L.CallerInformation($"Removing '{configFilePath}'...");

                    try
                    {
                        File.Delete(configFilePath);
                    }
                    catch (Exception ex)
                    {
                        L.CallerError(ex, $"{nameof(File.Delete)}() threw for '{configFilePath}'.");

                        return CriticalFailurePrompt(
                            ex,
                            $"Unable to remove '{ConfigFileName}'.\n" +
                            "\n" +
                            "As a result, 'SlashGaming Diablo II Free Resolution' will likely run into an error.");
                    }

                    return true;
                }
            }
        }

        public static bool Run()
        {
            Func<bool>[] launchChecks = new[]
            {
                CheckD2RegistrySettings,
                CheckSGD2FreeResJson,
            };

            using LoggedScope loggedScope = new($"Running {launchChecks.Length} launch check(s)...");

            for (int i = 0; i < launchChecks.Length; ++i)
            {
                var check = launchChecks[i];

                L.CallerInformation($"> {i + 1}/{launchChecks.Length}");

                if (!check())
                {
                    return false;
                }
            }

            return true;
        }
    }
}
