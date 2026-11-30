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
    /// Unverified binaries will NOT be marked as verified.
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
                result.IsVerified = true;
                result.AddInfo("Local simulation backend requires no native dependencies");
                return result;
            }

            var dllPath = Path.Combine(basePath, "WinDivert.dll");
            var sysPath = Path.Combine(basePath, "WinDivert64.sys");

            // Check file existence
            VerifyFileExists("WinDivert.dll", dllPath, result);
            VerifyFileExists("WinDivert64.sys", sysPath, result);

            // If files are missing, no point continuing
            if (result.Errors.Count > 0)
            {
                result.IsVerified = false;
                return result;
            }

            // Verify file sizes (basic sanity check)
            VerifyFileSizes(dllPath, sysPath, result);

            // Verify digital signatures - failure means NOT verified
            VerifySignatures(dllPath, sysPath, result);

            // Final determination: must have zero errors AND valid signatures
            result.IsVerified = result.Errors.Count == 0 &&
                               result.Warnings.Count(w => w.Contains("signature") || w.Contains("publisher")) == 0;

            return result;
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
        /// Missing or untrusted signatures result in verification failure.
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
                        result.AddError($"WinDivert.dll: Publisher not in trusted list: {dllSig.Publisher}");
                    }
                }
                else
                {
                    result.AddError("WinDivert.dll: No digital signature found - verification failed");
                }

                if (sysSig.IsSigned)
                {
                    result.AddInfo($"WinDivert64.sys: Signed by {sysSig.Publisher}");
                    if (!IsTrustedPublisher(sysSig.Publisher))
                    {
                        result.AddError($"WinDivert64.sys: Publisher not in trusted list: {sysSig.Publisher}");
                    }
                }
                else
                {
                    result.AddError("WinDivert64.sys: No digital signature found - verification failed");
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
    /// Result of dependency verification.
    /// </summary>
    public sealed class DependencyVerificationResult
    {
        public SimulationBackend Backend { get; set; }
        public bool IsVerified { get; set; }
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
                $"Verified: {(IsVerified ? "YES" : "NO")}",
                $"Errors: {Errors.Count}",
                $"Warnings: {Warnings.Count}"
            };

            if (Errors.Count > 0)
                parts.Add("\nERRORS:\n" + string.Join("\n", Errors.Select(e => "  - " + e)));

            if (Warnings.Count > 0)
                parts.Add("\nWARNINGS:\n" + string.Join("\n", Warnings.Select(w => "  - " + w)));

            return string.Join("\n", parts);
        }
    }
}