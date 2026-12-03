using System;
using System.Security.Cryptography;
using System.Text;

namespace CoopFacil.Helpers
{
    /// <summary>Cifrado AES-256-GCM para datos personales almacenados en la base de datos.</summary>
    public static class CifradoDatos
    {
        private const string Prefijo = "ENC:v1:";

        private static byte[] ObtenerClave()
        {
            string claveBase64 = System.Configuration.ConfigurationManager.AppSettings["DatosCifradosClave"];
            if (string.IsNullOrWhiteSpace(claveBase64))
                throw new InvalidOperationException("Falta AppSettings:DatosCifradosClave. Configure la clave maestra antes de iniciar la aplicación.");

            byte[] clave;
            try { clave = Convert.FromBase64String(claveBase64); }
            catch (FormatException) { throw new InvalidOperationException("DatosCifradosClave debe ser una clave Base64 válida."); }

            if (clave.Length != 32)
                throw new InvalidOperationException("DatosCifradosClave debe representar exactamente 32 bytes para AES-256.");
            return clave;
        }

        public static string Cifrar(string texto)
        {
            if (string.IsNullOrEmpty(texto)) return texto;
            if (EsCifrado(texto)) return texto;

            byte[] clave = ObtenerClave();
            byte[] nonce = RandomNumberGenerator.GetBytes(12);
            byte[] contenido = Encoding.UTF8.GetBytes(texto);
            byte[] cifrado = new byte[contenido.Length];
            byte[] etiqueta = new byte[16];

            using var aes = new AesGcm(clave, 16);
            aes.Encrypt(nonce, contenido, cifrado, etiqueta);

            byte[] paquete = new byte[nonce.Length + etiqueta.Length + cifrado.Length];
            Buffer.BlockCopy(nonce, 0, paquete, 0, nonce.Length);
            Buffer.BlockCopy(etiqueta, 0, paquete, nonce.Length, etiqueta.Length);
            Buffer.BlockCopy(cifrado, 0, paquete, nonce.Length + etiqueta.Length, cifrado.Length);
            return Prefijo + Convert.ToBase64String(paquete);
        }

        public static string Descifrar(string valor)
        {
            if (string.IsNullOrEmpty(valor) || !EsCifrado(valor)) return valor;

            byte[] clave = ObtenerClave();
            byte[] paquete = Convert.FromBase64String(valor.Substring(Prefijo.Length));
            if (paquete.Length < 28) throw new CryptographicException("Dato cifrado inválido.");

            byte[] nonce = paquete[..12];
            byte[] etiqueta = paquete[12..28];
            byte[] cifrado = paquete[28..];
            byte[] contenido = new byte[cifrado.Length];

            using var aes = new AesGcm(clave, 16);
            aes.Decrypt(nonce, cifrado, etiqueta, contenido);
            return Encoding.UTF8.GetString(contenido);
        }

        public static bool EsCifrado(string valor)
        {
            return valor != null && valor.StartsWith(Prefijo, StringComparison.Ordinal);
        }

        public static string HashBusqueda(string dato, string tipo)
        {
            if (string.IsNullOrWhiteSpace(dato)) return null;
            string normalizado = tipo == "dui"
                ? NormalizarDUI(dato)
                : NormalizarTelefono(dato);
            byte[] clave = ObtenerClave();
            byte[] contenido = Encoding.UTF8.GetBytes(tipo + "|" + normalizado);
            using var hmac = new HMACSHA256(clave);
            return Convert.ToHexString(hmac.ComputeHash(contenido)).ToLowerInvariant();
        }

        public static string NormalizarDUI(string dui)
        {
            if (string.IsNullOrWhiteSpace(dui)) return "";
            string digitos = new string((dui ?? "").Where(char.IsDigit).ToArray());
            return digitos.Length == 9 ? digitos.Substring(0, 8) + "-" + digitos.Substring(8) : digitos;
        }

        public static string NormalizarTelefono(string telefono)
        {
            if (string.IsNullOrWhiteSpace(telefono)) return "";
            string digitos = new string((telefono ?? "").Where(char.IsDigit).ToArray());
            return digitos.Length == 8 ? digitos.Substring(0, 4) + "-" + digitos.Substring(4) : digitos;
        }
    }
}
