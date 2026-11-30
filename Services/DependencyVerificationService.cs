using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using NetworkConditionSimulator.Models;

namespace NetworkConditionSimulator.Services
{
    /// <summary>
    /// Native dependency safety verification.
    /// Checks file existence, versions, signatures, and OS compatibility.
    /// NOTE: SHA256 hash verification against known good values is NOT implemented.
    /// Users must verify hashes manually from official WinDivert releases.
    /// A signing certificate alone does NOT constitute verified binary authenticity.
    /// </summary>
    public static class DependencyVerificationService
    {
        /// <summary>
        /// Minimum required Windows version for WinDivert.
        /// </summary>
        private static readonly Version _minWindowsVersion = new Version(10, 0, 10240); // Windows 10

        /// <summary>
        /// Verifies all required native dependencies for the specified backend.
        /// </summary>
        /// <param name="backend">Target simulation backend</param>
        /// <param name="basePath">Base directory to search for binaries</param>
        /// <returns>Verification result with details</returns>
        public static DependencyVerificationResult Verify(SimulationBackend backend, string basePath)
        {
            var result = new DependencyVerificationResult { Backend = backend };

            // Always verify OS compatibility regardless of backend
            VerifyOSCompatibility(result);

            if (backend == SimulationBackend.LocalSimulation)
            {
                result.VerificationState = VerificationState.Unsupported;
                result.AddInfo("Local simulation backend requires no native dependencies (native packet manipulation disabled)");
                return result;
            }

            var dllPath = Path.Combine(basePath, "WinDivert.dll");
            var sysPath = Path.Combine(basePath, "WinDivert64.sys");

            // Check file existence
            VerifyFileExists("WinDivert.dll", dllPath, result);
            VerifyFileExists("WinDivert64.sys", sysPath, result);

            // If files are missing, mark as failed
            if (result.Errors.Count > 0)
            {
                result.VerificationState = VerificationState.Failed;
                return result;
            }

            // Verify file sizes (basic sanity check)
            VerifyFileSizes(dllPath, sysPath, result);

            // Verify digital signatures - presence of signature does not equal verified authenticity
            VerifySignatures(dllPath, sysPath, result);

            // Final determination
            DetermineVerificationState(result);

            return result;
        }

        /// <summary>
        /// Determines the overall verification state based on collected results.
        /// </summary>
        private static void DetermineVerificationState(DependencyVerificationResult result)
        {
            // If any errors exist, verification failed
            if (result.Errors.Count > 0)
            {
                result.VerificationState = VerificationState.Failed;
                return;
            }

            // If signatures exist but publisher not trusted, unverified
            bool hasUntrustedPublisher = result.Warnings.Any(w => w.Contains("Publisher not in trusted list"));
            bool hasSignatureButNoTrust = result.Infos.Any(i => i.Contains("Signed by")) && hasUntrustedPublisher;

            if (hasSignatureButNoTrust)
            {
                result.VerificationState = VerificationState.Unverified;
                return;
            }

            // If signatures exist and publishers are trusted, but we cannot verify against known hashes
            bool hasTrustedSignatures = result.Infos.Any(i => i.Contains("Signed by")) &&
                                       !result.Warnings.Any(w => w.Contains("Publisher not in trusted list"));

            if (hasTrustedSignatures)
            {
                result.VerificationState = VerificationState.Unverified;
                result.AddWarning("Signed by trusted publisher, but binary authenticity not verified against known hashes");
                return;
            }

            // If no signatures at all
            result.VerificationState = VerificationState.Failed;
        }

        /// <summary>
        /// Verifies a single file's existence.
        /// </summary>
        private static void VerifyFileExists(string name, string path, DependencyVerificationResult result)
        {
            if (!File.Exists(path))
            {
                result.AddError($"{name}: NOT FOUND at {path}");
                return;
            }

            var info = new FileInfo(path);
            result.AddInfo($"{name}: Found ({info.Length:N0} bytes, modified {info.LastWriteTime:yyyy-MM-dd HH:mm:ss})");
        }

        /// <summary>
        /// Verifies file sizes are within expected ranges.
        /// </summary>
        private static void VerifyFileSizes(string dllPath, string sysPath, DependencyVerificationResult result)
        {
            var dllInfo = new FileInfo(dllPath);
            var sysInfo = new FileInfo(sysPath);

            // WinDivert.dll should be ~100-500KB
            if (dllInfo.Length < 50_000 || dllInfo.Length > 1_000_000)
            {
                result.AddError($"WinDivert.dll size unusual: {dllInfo.Length:N0} bytes (expected ~100-500KB)");
            }

            // WinDivert64.sys should be ~30-100KB
            if (sysInfo.Length < 20_000 || sysInfo.Length > 200_000)
            {
                result.AddError($"WinDivert64.sys size unusual: {sysInfo.Length:N0} bytes (expected ~30-100KB)");
            }
        }

        /// <summary>
        /// Verifies digital signatures using Windows Authenticode.
        /// A signature alone does not prove binary authenticity.
        /// </summary>
        private static void VerifySignatures(string dllPath, string sysPath, DependencyVerificationResult result)
        {
            try
            {
                var dllSig = GetSignatureInfo(dllPath);
                var sysSig = GetSignatureInfo(sysPath);

                if (dllSig.IsSigned)
                {
                    result.AddInfo($"WinDivert.dll: Signed by {dllSig.Publisher}");
                    if (!IsTrustedPublisher(dllSig.Publisher))
                    {
                        result.AddWarning($"WinDivert.dll: Publisher not in trusted list: {dllSig.Publisher}");
                    }
                }
                else
                {
                    result.AddError("WinDivert.dll: No digital signature found");
                }

                if (sysSig.IsSigned)
                {
                    result.AddInfo($"WinDivert64.sys: Signed by {sysSig.Publisher}");
                    if (!IsTrustedPublisher(sysSig.Publisher))
                    {
                        result.AddWarning($"WinDivert64.sys: Publisher not in trusted list: {sysSig.Publisher}");
                    }
                }
                else
                {
                    result.AddError("WinDivert64.sys: No digital signature found");
                }
            }
            catch (Exception ex)
            {
                result.AddError($"Signature verification failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Gets signature information for a file.
        /// </summary>
        private static SignatureInfo GetSignatureInfo(string filePath)
        {
            var info = new SignatureInfo();

            try
            {
                // Use PowerShell to get Authenticode signature
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = $"-NoProfile -Command \"(Get-AuthenticodeSignature '{filePath.Replace("'", "''")}').SignerCertificate | Select-Object Subject, Thumbprint | ConvertTo-Json\"",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8
                };

                using var proc = Process.Start(psi);
                if (proc == null)
                {
                    return info;
                }
                var output = proc.StandardOutput.ReadToEnd();
                proc.WaitForExit(5000);

                if (proc.ExitCode == 0 && !string.IsNullOrWhiteSpace(output))
                {
                    // Parse JSON output
                    dynamic? json = System.Text.Json.JsonSerializer.Deserialize<dynamic>(output);
                    if (json != null)
                    {
                        info.IsSigned = true;
                        info.Publisher = json.Subject?.ToString() ?? "Unknown";
                        info.Thumbprint = json.Thumbprint?.ToString() ?? "";
                    }
                }
            }
            catch
            {
                // Signature check failed - will be treated as unsigned
            }

            return info;
        }

        /// <summary>
        /// Checks if publisher is in trusted list.
        /// This list is for reference only - does not constitute authenticity verification.
        /// </summary>
        private static bool IsTrustedPublisher(string publisher)
        {
            var trustedPublishers = new[]
            {
                "Reqrypt Inc.",
                "Basil Hendroff",
                "WinDivert"
            };

            return trustedPublishers.Any(tp => publisher.Contains(tp, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Verifies OS compatibility.
        /// </summary>
        private static void VerifyOSCompatibility(DependencyVerificationResult result)
        {
            var osVersion = Environment.OSVersion.Version;
            result.AddInfo($"OS Version: {osVersion}");

            if (osVersion < _minWindowsVersion)
            {
                result.AddError($"Windows version {osVersion} is below minimum required {_minWindowsVersion} (Windows 10)");
            }
            else
            {
                result.AddInfo($"OS version meets minimum requirement ({_minWindowsVersion})");
            }

            // Check if 64-bit
            if (!Environment.Is64BitOperatingSystem)
            {
                result.AddError("32-bit OS not supported - WinDivert requires 64-bit Windows");
            }
            else
            {
                result.AddInfo("64-bit OS confirmed");
            }
        }

        /// <summary>
        /// Signature information container.
        /// </summary>
        private sealed class SignatureInfo
        {
            public bool IsSigned { get; set; }
            public string Publisher { get; set; } = "";
            public string Thumbprint { get; set; } = "";
        }
    }

    /// <summary>
    /// Verification state for native dependencies.
    /// </summary>
    public enum VerificationState
    {
        /// <summary>
        /// Native dependencies not applicable (local simulation backend).
        /// </summary>
        Unsupported,

        /// <summary>
        /// Verification passed - all checks successful including hash verification.
        /// NOTE: Hash verification against known good releases is NOT currently implemented.
        /// This state is reserved for future use when hash verification is added.
        /// </summary>
        Verified,

        /// <summary>
        /// Files present and signed, but authenticity not verified against known hashes.
        /// Native packet manipulation should remain disabled.
        /// </summary>
        Unverified,

        /// <summary>
        /// Verification failed - missing files, invalid signatures, OS incompatible, or other errors.
        /// </summary>
        Failed
    }

    /// <summary>
    /// Result of dependency verification.
    /// </summary>
    public sealed class DependencyVerificationResult
    {
        public SimulationBackend Backend { get; set; }
        public VerificationState VerificationState { get; set; } = VerificationState.Failed;

        /// <summary>
        /// Legacy property for backward compatibility.
        /// True only when VerificationState is Verified.
        /// </summary>
        public bool IsVerified => VerificationState == VerificationState.Verified;

        public List<string> Errors { get; } = new();
        public List<string> Warnings { get; } = new();
        public List<string> Infos { get; } = new();

        public void AddError(string message) => Errors.Add(message ?? "Unknown error");
        public void AddWarning(string message) => Warnings.Add(message ?? "Unknown warning");
        public void AddInfo(string message) => Infos.Add(message ?? "Unknown info");

        public string GetSummary()
        {
            var parts = new List<string>
            {
                $"Backend: {Backend}",
                $"Verification State: {VerificationState}",
                $"Errors: {Errors.Count}",
                $"Warnings: {Warnings.Count}"
            };

            if (Errors.Count > 0)
                parts.Add("\nERRORS:\n" + string.Join("\n", Errors.Select(e => "  - " + e)));

            if (Warnings.Count > 0)
                parts.Add("\nWARNINGS:\n" + string.Join("\n", Warnings.Select(w => "  - " + w)));

            if (Infos.Count > 0)
                parts.Add("\nINFO:\n" + string.Join("\n", Infos.Select(i => "  - " + i)));

            return string.Join("\n", parts);
        }
    }
}