using System.Security.Cryptography;
using System.Text;

namespace ChecklistService.Security
{
    public static class InternalSecret
    {
        public static bool IsValid(string? provided, string? expected)
        {
            if (string.IsNullOrEmpty(provided) || string.IsNullOrEmpty(expected))
                return false;

            return CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(provided),
                Encoding.UTF8.GetBytes(expected));
        }
    }
}
