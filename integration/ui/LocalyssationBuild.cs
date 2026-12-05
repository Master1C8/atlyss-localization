using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using HarmonyLib;
using Localyssation.Util;

namespace VNRevival.Atlyss
{
    internal static class LocalyssationBuild
    {
        private const string DesperaskiHash = "02c65c25229eecc33aff4c59a0b38fd225caf08c08b24f7d14aec0eb8df89b56";
        private const string DesperaskiCompatibilityHash = "d5bf2fce2d790c5d25e6153d8f2ffe399db0771ac984997398518309ae13ecb9";
        private const string AlhenixHash = "083daeebdac289046be2b8e00e6701010cc4d6921fde96980fe769191cdb99b1";
        private static readonly Lazy<string> Hash = new Lazy<string>(() =>
        {
            using (var stream = File.OpenRead(typeof(KeyUtil).Assembly.Location))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        });

        internal static bool IsAlhenix => Hash.Value == AlhenixHash;
        internal static bool IsDesperaskiCompatibility => Hash.Value == DesperaskiCompatibilityHash;
        internal static bool HasVerifiedTooltipPatches => IsAlhenix || IsDesperaskiCompatibility || Hash.Value == DesperaskiHash;

        // HarmonyX can expose a MonoMod wrapper instead of the original patch method.
        internal static bool MatchesTranspiler(Patch patch, string owner, string originalType, string originalMethod)
        {
            if (patch.owner != owner)
                return false;
            var method = patch.PatchMethod;
            var type = method.DeclaringType;
            return type?.FullName == originalType && method.Name == originalMethod
                || type?.Name.StartsWith("DMD<>?", StringComparison.Ordinal) == true
                    && method.Name == $"TranspilerWrapper<{originalType}::{originalMethod}>";
        }

        internal static string DescribePatches(IEnumerable<Patch> patches) =>
            patches == null ? "none" : string.Join(", ",
                patches.Select(patch => $"{patch.owner}: {patch.PatchMethod.DeclaringType?.FullName}.{patch.PatchMethod.Name}"));
    }
}
