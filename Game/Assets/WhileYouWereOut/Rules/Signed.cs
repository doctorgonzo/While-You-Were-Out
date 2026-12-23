using System;
using System.Security.Cryptography;
using System.Text;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// Checks that a version of the game is one we released. Every release is signed with a key that never leaves the
    /// machine it's built on. This is the public half of it, which can only check. So whoever runs a server can hand out
    /// our versions, and nothing else.
    /// </summary>
    public static class Signed
    {
        const string Modulus = "4aipMREhZeNb4Al29CNBsS4wdT1Nl8zYFtsgy0h9VDBc/CCOaZRb5+S0yzlU+31gT/JUfbDfv3/M58rS8VUoH1cvJ+kWSs/aTtRw+ccot5cJW01kt2sw/Jls7iVJ+ae8crJrgqWvtUxTeSCQQs6Ztgahr+uD46jOJcpwQTgI+5z/qHtufNDfvTETMFj1YU+xI2akiJcRvKFr5j50Ftv2Ejc3nGFNeEllHgTY4D0BU4SuAqAohdZT/xu/BxwcN+5yl5FFwBUwJyIqs0KWuyYdca1YT+CuS8eSYuHq9H5JAGNR5UYhqZgRm6wifchOROVzoJE2op1k4mk2l8D+Ckt3jUtQ3QhEHo/5Z2/RvosmZxoIlPebhKmR7WOenCrPXAqZWKVBrXbSGP2PUN1eK58K41Z5h5MZgSMxuvKZzrezP2tMrKkNppHKGrytmVCMI6QnJgUBp7AeXMhvUl+re69dyD9feb/kqIrXORC9423sBNxBpSFXuVeqvfmHvm1Qab4t";
        const string Exponent = "AQAB";

        /// <summary>What gets signed: which version it is, and exactly which file.</summary>
        public static byte[] Words(string version, string sha256, long size) => Encoding.UTF8.GetBytes($"While You Were Out\n{version}\n{sha256}\n{size}");

        public static bool IsOurs(string version, string sha256, long size, string signature) =>
            version != null && sha256 != null && IsOurs(Words(version, sha256, size), signature);

        public static bool IsOurs(byte[] words, string signature)
        {
            if (string.IsNullOrEmpty(signature)) return false;
            try
            {
                using var key = RSA.Create();
                key.ImportParameters(new RSAParameters { Modulus = Convert.FromBase64String(Modulus), Exponent = Convert.FromBase64String(Exponent) });
                return key.VerifyData(words, Convert.FromBase64String(signature), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            }
            catch (Exception e) when (e is FormatException || e is CryptographicException)
            {
                return false;
            }
        }
    }
}
