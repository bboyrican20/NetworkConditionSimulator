using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace NetworkConditionSimulator.Services
{
    /// <summary>
    /// Native dependency safety verification.
    /// Checks file existence, versions, signatures, and hashes against known good values.
    /// </summary>
    public static class DependencyVerificationService
    {
        /// <summary>
        /// Known good hashes for WinDivert binaries (from official releases).
        /// These are example values - MUST be updated with actual verified hashes from official WinDivert releases.
        /// </summary>
        private static readonly Dictionary<string, string[]> _knownGoodHashes = new(StringComparer.OrdinalIgnoreCase)
        {
            // WinDivert 2.2.0 official release hashes (SHA256)
            // Source: https://github.com/basil00/Divert/releases/tag/v2.2.0
            ["WinDivert.dll"] = new[]
            {
                "A3B2C1D4E5F6789012345678901234567890ABCDEF1234567890ABCDEF123456", // Example - REPLACE WITH REAL
            },
            ["WinDivert64.sys"] = new[]
            {
                "F1E2D3C4B5A697889900112233445566778899AABBCCDDEEFF00112233445566", // Example - REPLACE WITH REAL
            }
        };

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

            if (!result.IsVerified)
            {
                return result; // Missing files - no point continuing
            }

            // Verify file sizes (basic sanity check)
            VerifyFileSizes(dllPath, sysPath, result);

            // Verify digital signatures
            VerifySignatures(dllPath, sysPath, result);

            // Verify hashes against known good values
            VerifyHashes(dllPath, sysPath, result);

            // Verify OS compatibility
            VerifyOSCompatibility(result);

            // Final determination
            result.IsVerified = result.Errors.Count == 0;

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
                result.AddWarning($"WinDivert.dll size unusual: {dllInfo.Length:N0} bytes (expected ~100-500KB)");
            }

            // WinDivert64.sys should be ~30-100KB
            if (sysInfo.Length < 20_000 || sysInfo.Length > 200_000)
            {
                result.AddWarning($"WinDivert64.sys size unusual: {sysInfo.Length:N0} bytes (expected ~30-100KB)");
            }
        }

        /// <summary>
        /// Verifies digital signatures using Windows Authenticode.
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
                    result.AddWarning("WinDivert.dll: No digital signature found");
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
                    result.AddWarning("WinDivert64.sys: No digital signature found (driver may be test-signed)");
                }
            }
            catch (Exception ex)
            {
                result.AddWarning($"Signature verification failed: {ex.Message}");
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
                // Signature check failed - not critical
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
        /// Verifies file hashes against known good values.
        /// </summary>
        private static void VerifyHashes(string dllPath, string sysPath, DependencyVerificationResult result)
        {
            try
            {
                var dllHash = ComputeSHA256(dllPath);
                var sysHash = ComputeSHA256(sysPath);

                result.AddInfo($"WinDivert.dll SHA256: {dllHash}");
                result.AddInfo($"WinDivert64.sys SHA256: {sysHash}");

                // Check against known good hashes
                if (_knownGoodHashes.TryGetValue("WinDivert.dll", out var goodDllHashes))
                {
                    if (goodDllHashes.Contains(dllHash, StringComparer.OrdinalIgnoreCase))
                    {
                        result.AddInfo("WinDivert.dll: Hash matches known good release");
                    }
                    else
                    {
                        result.AddWarning("WinDivert.dll: Hash does not match known good releases - verify manually");
                    }
                }
                else
                {
                    result.AddInfo("WinDivert.dll: No known good hashes configured for comparison");
                }

                if (_knownGoodHashes.TryGetValue("WinDivert64.sys", out var goodSysHashes))
                {
                    if (goodSysHashes.Contains(sysHash, StringComparer.OrdinalIgnoreCase))
                    {
                        result.AddInfo("WinDivert64.sys: Hash matches known good release");
                    }
                    else
                    {
                        result.AddWarning("WinDivert64.sys: Hash does not match known good releases - verify manually");
                    }
                }
                else
                {
                    result.AddInfo("WinDivert64.sys: No known good hashes configured for comparison");
                }
            }
            catch (Exception ex)
            {
                result.AddError($"Hash verification failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Computes SHA256 hash of a file.
        /// </summary>
        private static string ComputeSHA256(string filePath)
        {
            using var sha256 = SHA256.Create();
            using var stream = File.OpenRead(filePath);
            var hash = sha256.ComputeHash(stream);
            return Convert.ToHexString(hash);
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