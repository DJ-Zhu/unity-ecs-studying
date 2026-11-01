using System;
using System.Security.Cryptography;
using System.Text;

namespace ArenaDemo.Editor.Pcg
{
    public static class PcgFingerprint
    {
        public static string Hash(string text)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text ?? ""))).Replace("-", "").ToLowerInvariant();
        }
    }
}
