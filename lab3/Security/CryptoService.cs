using System.Security.Cryptography;
using System.Text;

namespace lab3.Security
{
    public class Cryptography(string passphrase)
    {
        private static readonly byte[] _Salt = Encoding.UTF8.GetBytes("np-chat-lab3-salt");
        private const int _Iterations = 100_000;
        private const int _OutputLength = 32;
        private readonly byte[] _key = Rfc2898DeriveBytes.Pbkdf2(
            passphrase,
            _Salt,
            _Iterations,
            HashAlgorithmName.SHA256,
            _OutputLength);

        public (string, byte[], byte[]) Encrypt(string plainText)
        {
            byte[] plainBytes = Encoding.UTF8.GetBytes(plainText);
            byte[] nonce = RandomNumberGenerator.GetBytes(12);
            byte[] cipherBytes = new byte[plainBytes.Length];
            byte[] tag = new byte[16];
            using var aes = new AesGcm(_key, 16);
            aes.Encrypt(nonce, plainBytes, cipherBytes, tag);
            string cipherText = Convert.ToBase64String(cipherBytes);
            return (cipherText, nonce, tag);
        }

        public string? Decrypt(string cipherText, byte[] nonce, byte[] tag)
        {
            try
            {
                byte[] cipherBytes = Convert.FromBase64String(cipherText);
                byte[] plainBytes = new byte[cipherBytes.Length];
                using var aes = new AesGcm(_key, 16);
                aes.Decrypt(nonce, cipherBytes, tag, plainBytes);
                string plainText = Encoding.UTF8.GetString(plainBytes);
                return plainText;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}

