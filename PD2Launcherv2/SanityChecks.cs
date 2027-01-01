using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using PD2Launcherv2.Utils;
using PD2Launcherv2.Utils.Gl;
using PD2Shared.Logging;
using PD2Shared.Mpq;
using PD2Shared.Utils;
using PD2Shared.Utils.PInvoke;
using static PD2Shared.Logging.LoggingStatic;

namespace PD2Launcherv2
{
    internal static class SanityChecks
    {
        private static bool FailurePrompt(string message)
        {
            return FailurePrompt(exception: null!, message);
        }

        private static bool FailurePrompt(Exception exception, string message)
        {
            L.CallerDebug("Prompting the user...");

            if (MsgBox.Exception(
                exception,
                message + "\n" +
                "\n" +
                "Continue regardless?",
                MessageBoxImage.Warning,
                MessageBoxButton.YesNo,
                MessageBoxResult.No) == MessageBoxResult.No)
            {
                return false;
            }

            L.CallerWarning("User ignored sanity check failure.");
            return true;
        }

        private static bool CheckGameDirPathEncoding()
        {
            string gameDirPath = Env.GetCwd();

            var encodingAltNames = new string[] { Env.AnsiEncoding.WebName, Env.AnsiEncoding.BodyName, Env.AnsiEncoding.HeaderName }
                .Where(n => !string.IsNullOrEmpty(n))
                .Distinct()
                .Select(n => $"'{n}'");
            string encodingDisplayName = $"'{Env.AnsiEncoding.EncodingName}' (aka {string.Join(", ", encodingAltNames)})";

            string roundTrip = Env.AnsiEncoding.GetString(Encoding.Convert(Encoding.Unicode, Env.AnsiEncoding, Encoding.Unicode.GetBytes(gameDirPath)));

            if (roundTrip != gameDirPath)
            {
                L.CallerWarning($"Game directory '{gameDirPath}' cannot be represented in system-default ANSI encoding: {encodingDisplayName}.");

                if (!FailurePrompt(
                    $"Game directory '{gameDirPath}' cannot be represented in system-default ANSI encoding: {encodingDisplayName}.\n" +
                    "\n" +
                    $"Problematic characters: '{new string(gameDirPath.Except(roundTrip).Distinct().ToArray())}'.\n" +
                    "\n" +
                    "This will likely cause PD2 to crash."))
                {
                    return false;
                }
            }
            else
            {
                L.CallerInformation($"Game directory '{gameDirPath}' can be represented in system-default ANSI encoding: {encodingDisplayName}.");
            }

            return true;
        }

        private static bool CheckIfDirectoriesWritable()
        {
            {
                string dirPath = Env.ProcessDirPath;

                var ex = Env.CheckIfDirectoryIsWritable(dirPath);

                if (ex != null)
                {
                    L.CallerWarning(ex, $"Launcher directory '{dirPath}' is not writable.");

                    if (!FailurePrompt(
                        $"Launcher directory '{dirPath}' is not writable.\n" +
                        "\n" +
                        "This can lead to unexpected issues."))
                    {
                        return false;
                    }
                }
                else
                {
                    L.CallerInformation($"Launcher directory '{dirPath}' is writable.");
                }
            }

            {
                string dirPath = Env.GetCwd();

                var ex = Env.CheckIfDirectoryIsWritable(dirPath);

                if (ex != null)
                {
                    L.CallerWarning(ex, $"Launcher working directory '{dirPath}' is not writable.");

                    if (!FailurePrompt(
                        $"Launcher working directory '{dirPath}' is not writable.\n" +
                        "\n" +
                        "This can lead to unexpected issues."))
                    {
                        return false;
                    }
                }
                else
                {
                    L.CallerInformation($"Launcher working directory '{dirPath}' is writable.");
                }
            }

            return true;
        }

        private static bool CheckMsvc2019Runtime()
        {
            const string DllFileName = "msvcp140.dll";
            Version DllMinVersion = new(14, 20); // Visual C++ 14.20 released alongside first Visual Studio 2019 (version 16.0.0)

            IntPtr hModule = IntPtr.Zero;
            Version? dllVersion = null;

            try
            {
                hModule = Kernel32.LoadLibrary(DllFileName);

                if (hModule == IntPtr.Zero)
                {
                    L.CallerWarning(Win32.GetLastErrorMessage(nameof(Kernel32.LoadLibrary), DllFileName));
                }
                else
                {
                    string? modulePath = Kernel32.GetModuleFileName(hModule);

                    if (modulePath == null)
                    {
                        L.CallerWarning(Win32.GetLastErrorMessage(nameof(Kernel32.GetModuleFileName)));
                    }
                    else
                    {
                        try
                        {
                            var vi = FileVersionInfo.GetVersionInfo(modulePath);

                            if (vi.ProductVersion == null)
                            {
                                L.CallerWarning($"{modulePath} contains no version information");
                            }
                            else
                            {
                                dllVersion = new Version(vi.ProductMajorPart, vi.ProductMinorPart, vi.ProductBuildPart, vi.ProductPrivatePart);
                            }
                        }
                        catch (FileNotFoundException ex)
                        {
                            L.CallerWarning(ex, $"{nameof(FileVersionInfo.GetVersionInfo)}() failed for '{modulePath}'.");
                        }
                    }
                }

                L.CallerWrite(
                    dllVersion == null ? Serilog.Events.LogEventLevel.Warning : Serilog.Events.LogEventLevel.Information,
                    $"{DllFileName} version: {(dllVersion == null ? "Unknown" : dllVersion)}"
                );
            }
            finally
            {
                if (hModule != IntPtr.Zero)
                {
                    if (!Kernel32.FreeLibrary(hModule))
                    {
                        L.CallerWarning(Win32.GetLastErrorMessage(nameof(Kernel32.FreeLibrary)));
                    }
                }
            }

            if (dllVersion >= DllMinVersion)
            {
                L.CallerInformation($"MSVC runtime meets version requirement of >= {DllMinVersion}");
                return true;
            }
            else
            {
                L.CallerWarning($"MSVC runtime does not meet version requirement of >= {DllMinVersion}");
            }

            return FailurePrompt(
                $"x86 MSVC 2019 runtime does not seem to be present.\n" +
                "\n" +
                "This will render PD2 unable to run.");
        }

        private static bool CheckDDrawLibrary()
        {
            const string DllFileName = "ddraw.dll";
            string dllExpectedPath = Path.Combine(Env.ProcessDirPath, DllFileName);

            if (!File.Exists(dllExpectedPath))
            {
                L.CallerWarning($"PD2-provided {DllFileName} not found under '{dllExpectedPath}'.");
            }

            IntPtr hModule = IntPtr.Zero;
            string? modulePath = null;
            FileVersionInfo? fileVersionInfo = null;

            try
            {
                L.CallerInformation($"Loading {DllFileName}...");

                hModule = Kernel32.LoadLibrary(DllFileName);

                if (hModule == IntPtr.Zero)
                {
                    L.CallerWarning(Win32.GetLastErrorMessage(nameof(Kernel32.LoadLibrary), DllFileName));
                }
                else
                {
                    modulePath = Kernel32.GetModuleFileName(hModule);

                    if (modulePath == null)
                    {
                        L.CallerWarning(Win32.GetLastErrorMessage(nameof(Kernel32.GetModuleFileName)));
                    }
                    else
                    {
                        try
                        {
                            fileVersionInfo = FileVersionInfo.GetVersionInfo(modulePath);
                        }
                        catch (FileNotFoundException ex)
                        {
                            L.CallerWarning(ex, $"{nameof(FileVersionInfo.GetVersionInfo)}() failed for '{modulePath}'.");
                        }
                    }
                }
            }
            finally
            {
                if (hModule != IntPtr.Zero)
                {
                    if (!Kernel32.FreeLibrary(hModule))
                    {
                        L.CallerWarning(Win32.GetLastErrorMessage(nameof(Kernel32.FreeLibrary)));
                    }
                }
            }

            if (modulePath == null)
            {
                return true;
            }

            if (!modulePath.Equals(dllExpectedPath, StringComparison.OrdinalIgnoreCase))
            {
                L.CallerWarning($"Loaded '{modulePath}' instead of expected '{dllExpectedPath}'.");
            }
            else
            {
                L.CallerInformation($"Loaded '{modulePath}'.");
            }

            if (fileVersionInfo == null)
            {
                return true;
            }

            if (fileVersionInfo.ProductName == null)
            {
                L.CallerWarning($"{DllFileName} contains no ProductName.");

                return true;
            }

            if (fileVersionInfo.ProductName.Contains("d7vk", StringComparison.OrdinalIgnoreCase))
            {
                L.CallerWarning($"{DllFileName} with ProductName '{fileVersionInfo.ProductName}' recognized as D7VK.");

                return FailurePrompt(
                    "Detected presence of D7VK ddraw.dll library that is known to trigger anti-cheat version compatibility warning and prohibit online play.\n" +
                    "\n" +
                    "Make sure to disable D7VK before running PD2.");
            }
            else if (fileVersionInfo.ProductName.Contains("cnc-ddraw", StringComparison.OrdinalIgnoreCase))
            {
                L.CallerInformation($"{DllFileName} with ProductName '{fileVersionInfo.ProductName}' recognized as cnc-ddraw.");
            }
            else if (fileVersionInfo.ProductName.Contains("Microsoft® Windows® Operating System", StringComparison.OrdinalIgnoreCase))
            {
                L.CallerInformation($"{DllFileName} with ProductName '{fileVersionInfo.ProductName}' recognized as a Windows built-in.");
            }
            else if (fileVersionInfo.ProductName.StartsWith("Wine ", StringComparison.OrdinalIgnoreCase))
            {
                L.CallerInformation($"{DllFileName} with ProductName '{fileVersionInfo.ProductName}' recognized as a Wine built-in.");
            }
            else if (fileVersionInfo.ProductName.Equals("Wine", StringComparison.OrdinalIgnoreCase))
            {
                L.CallerInformation($"{DllFileName} with ProductName '{fileVersionInfo.ProductName}' recognized as a Proton built-in.");
            }
            else
            {
                L.CallerWarning($"{DllFileName} with ProductName '{fileVersionInfo.ProductName}' not recognized.");
            }

            return true;
        }

        private static bool CheckIfMpqsExist()
        {
            var dirPath = Env.GetBaseGameDirPath();

            var missingMpqs = KnownMpqEx.Values
                .Where(mpq => !mpq.IsNonStandard())
                .Where(mpq =>
                {
                    var fileName = mpq.ToFileName();

                    var res = File.Exists(Path.Join(dirPath, fileName));

                    if (!res)
                    {
                        L.CallerWarning($"'{fileName}' not found in '{dirPath}'.");
                    }

                    return !res;
                })
                .ToArray();

            if (missingMpqs.Any())
            {
                if (!FailurePrompt(
                    $"Unable to find all Diablo II MPQs in '{dirPath}'.\n" +
                    "\n" +
                    $"MPQs missing ({missingMpqs.Length}/{KnownMpqEx.Values.Count(mpq => !mpq.IsNonStandard())}):\n" +
                    $"{string.Join(separator: null, missingMpqs.Select(mpq => $"* {mpq.ToFileName()}\n"))}" +
                    "\n" +
                    "This will likely cause PD2 to crash."))
                {
                    return false;
                }
            }
            else
            {
                L.CallerInformation($"All expected Diablo II MPQs found in '{dirPath}'.");
            }

            return true;
        }

        private static bool CheckIfNonStandardMpqsExist()
        {
            var dirPath = Env.GetBaseGameDirPath();

            var nonStandardMpqs = KnownMpqEx.Values
                .Where(mpq => mpq.IsNonStandard())
                .Where(mpq =>
                {
                    var fileName = mpq.ToFileName();

                    var res = File.Exists(Path.Join(dirPath, fileName));

                    if (res)
                    {
                        L.CallerWarning($"Non-standard '{fileName}' found in '{dirPath}'.");
                    }

                    return res;
                })
                .ToArray();

            if (nonStandardMpqs.Any())
            {
                if (!FailurePrompt(
                    $"Non-standard Diablo II MPQs found in '{dirPath}':\n" +
                    $"{string.Join(separator: null, nonStandardMpqs.Select(mpq => $"* {mpq.ToFileName()}\n"))}" +
                    "\n" +
                    "Presence of these files indicates tampering with game assets and will likely cause subsequent MPQ verification to fail and ultimately PD2 to crash."))
                {
                    return false;
                }
            }
            else
            {
                L.CallerInformation($"No non-standard MPQs found in '{dirPath}'.");
            }

            return true;
        }

        private static bool CreateMpqHierarchy(ref MpqHierarchy? hierarchy)
        {
            try
            {
                hierarchy = MpqHierarchy.Create(Env.GetBaseGameDirPath());

                return true;
            }
            catch (StormLibException ex)
            {
                L.CallerError(ex, $"Failed to create MPQ hierarchy from '{Env.GetBaseGameDirPath()}'.");

                return FailurePrompt(ex, $"Failed to create MPQ hierarchy from '{Env.GetBaseGameDirPath()}'.");
            }
        }

        private static bool VerifyMpqLanguageVersion(MpqHierarchy? hierarchy)
        {
            if (hierarchy == null)
            {
                L.CallerWarning("Bailing due to MPQ hierarchy failure.");
                return true;
            }

            var baseLanguageVersion = LanguageVersion.Unknown;
            var expansionLanguageVersion = LanguageVersion.Unknown;

            try
            {
                baseLanguageVersion = Mpq.DetectBaseLanguageVersion(hierarchy);
            }
            catch (StormLibException ex)
            {
                L.CallerWarning(ex, $"{nameof(Mpq.DetectBaseLanguageVersion)}() failed.");
            }

            try
            {
                expansionLanguageVersion = Mpq.DetectExpansionLanguageVersion(hierarchy);
            }
            catch (StormLibException ex)
            {
                L.CallerWarning(ex, $"{nameof(Mpq.DetectExpansionLanguageVersion)}() failed.");
            }

            L.CallerWrite(baseLanguageVersion == LanguageVersion.English ? Serilog.Events.LogEventLevel.Information : Serilog.Events.LogEventLevel.Warning,
                $"Diablo II MPQs language version: {baseLanguageVersion}");
            L.CallerWrite(expansionLanguageVersion == LanguageVersion.English ? Serilog.Events.LogEventLevel.Information : Serilog.Events.LogEventLevel.Warning,
                $"Expansion MPQs language version: {expansionLanguageVersion}");

            if (baseLanguageVersion != LanguageVersion.English ||
                expansionLanguageVersion != LanguageVersion.English)
            {
                if (!FailurePrompt(
                    $"Both Diablo II and Expansion MPQs need to be {LanguageVersion.English} versions in order for PD2 to work.\n" +
                    "\n" +
                    $"Detected language versions:\n" +
                    $"Diablo II: {baseLanguageVersion}\n" +
                    $"Expansion: {expansionLanguageVersion}\n" +
                    "\n" +
                    "This will likely cause PD2 to crash."))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool VerifyBNetFiles(MpqHierarchy? hierarchy)
        {
            if (hierarchy == null)
            {
                L.CallerWarning("Bailing due to MPQ hierarchy failure.");
                return true;
            }

            bool baseCdKeyFilePresent = Mpq.CheckBaseCdKeyFile(hierarchy);
            bool expCdKeyFilePresent = Mpq.CheckExpCdKeyFile(hierarchy);
            bool ownerNameFilePresent = Mpq.CheckOwnerNameFile(hierarchy);

            static string getStatusStr(bool isPresent)
            {
                return isPresent ? string.Empty : " -- MISSING/INVALID";
            }

            if (!baseCdKeyFilePresent || !expCdKeyFilePresent || !ownerNameFilePresent)
            {
                return FailurePrompt(
                    "In order to play PD2 online, the following information must be present in base MPQs:\n" +
                    "\n" +
                    $"* Diablo II CD-Key{getStatusStr(baseCdKeyFilePresent)}\n" +
                    $"* Expansion CD-Key{getStatusStr(expCdKeyFilePresent)}\n" +
                    $"* Owner name{getStatusStr(ownerNameFilePresent)}\n" +
                    "\n" +
                    "This will make it impossible to connect to PD2 online service.");
            }

            return true;
        }

        private static bool VerifyMpqsQuick(MpqHierarchy? hierarchy)
        {
            if (hierarchy == null)
            {
                L.CallerWarning("Bailing due to MPQ hierarchy failure.");
                return true;
            }

            var failures = Mpq.QuickVerifyMpqs(hierarchy);

            if (failures.Any(f => f.IsError))
            {
                var errorCount = failures.Count(f => f.IsError);

                var affectedMpqs = failures
                    .Where(f => f.IsError)
                    .Select(f => f.ExpectedMpq)
                    .OrderBy(f => f)
                    .Distinct();

                L.CallerError($"{nameof(Mpq.QuickVerifyMpqs)}() failed with {errorCount} error(s). Affected MPQs: {string.Join(", ", affectedMpqs.Select(mpq => mpq.ToFileName()))}");

                var affectedMpqsStr = $"{string.Join(separator: null, affectedMpqs.Select(mpq => $"* {mpq.ToFileName()}\n"))}";

                if (!FailurePrompt(
                    $"Quick MPQ verification encountered {errorCount} error(s).\n" +
                    "\n" +
                    $"MPQs affected:\n" +
                    affectedMpqsStr +
                    "\n" +
                    "This will likely cause PD2 to crash."))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool TestGlContext()
        {
            using LoggedRoutine loggedRoutine = new();

            const string FlagFileName = "flag.SanityCheck.GL";
            string FlagFilePath = Path.Combine(Env.GetLauncherFilesRootDirPath(), FlagFileName);

            // Check for an existing flag file
            if (File.Exists(FlagFilePath))
            {
                L.CallerWarning($"Found an existing flag file: '{FlagFilePath}'.");

                if (MsgBox.Warn(
                    "Launcher has detected to have previously crashed while attempting to test GL context creation.\n" +
                    "\n" +
                    "Would you like to run the test as normal?",
                    MessageBoxButton.YesNo,
                    MessageBoxResult.Yes) == MessageBoxResult.Yes)
                {
                    L.CallerDebug("User agreed to run the test -- attempting to remove the flag file...");

                    // Let this throw on failure
                    File.Delete(FlagFilePath);
                }
                else
                {
                    L.CallerWarning("User declined to run the test -- leaving the flag file intact.");

                    return true;
                }
            }

            // Create a flag file. (Let these throw on failure).
            {
                L.CallerDebug($"Attempting to create a flag file: '{FlagFilePath}'...");

                Env.EnsureDirectoryExists(FlagFilePath);

                using var stream = new FileStream(
                    FlagFilePath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    bufferSize: 0,
                    FileOptions.WriteThrough);
            }

            GlTest.CreateBestCtx();

            // ...and remove the flag file in the end. (This should not fail).
            File.Delete(FlagFilePath);

            // This is too early to complain about any issues with GL.
            // Evaluate GlTest.BestCtx in light of current launcher options in MainWindow.
            return true;
        }

        public static bool Run(bool skipMpqChecks = false)
        {
            MpqHierarchy? hierarchy = null;

            bool shouldSkipMpqChecks()
            {
                if (skipMpqChecks)
                {
                    L.CallerWarning($"Skipping due to MPQ checks being explicitly disabled.");
                    return true;
                }

                return false;
            }

            Func<bool>[] sanityChecks = new[]
            {
                CheckGameDirPathEncoding,
                CheckIfDirectoriesWritable,
                CheckMsvc2019Runtime,
                CheckDDrawLibrary,
                () => shouldSkipMpqChecks() || CheckIfMpqsExist(),
                () => shouldSkipMpqChecks() || CheckIfNonStandardMpqsExist(),
                () => shouldSkipMpqChecks() || CreateMpqHierarchy(ref hierarchy),
                () => shouldSkipMpqChecks() || VerifyMpqLanguageVersion(hierarchy),
                () => shouldSkipMpqChecks() || VerifyBNetFiles(hierarchy),
                () => shouldSkipMpqChecks() || VerifyMpqsQuick(hierarchy),
                TestGlContext
            };

            using LoggedScope loggedScope = new($"Running {sanityChecks.Length} sanity check(s)...");

            for (int i = 0; i < sanityChecks.Length; ++i)
            {
                var check = sanityChecks[i];

                L.CallerInformation($"> {i + 1}/{sanityChecks.Length}");

                if (!check())
                {
                    return false;
                }
            }

            return true;
        }
    }
}
