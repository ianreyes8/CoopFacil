using System;
using MySqlConnector;

namespace CoopFacil.Helpers
{
    public static class MigracionDatosCifrados
    {
        public static void Ejecutar()
        {
            string conexion = BancoDatos.Conexion;
            if (string.IsNullOrWhiteSpace(conexion))
                throw new InvalidOperationException("No hay conexión configurada para migrar los datos personales.");

            using var con = new MySqlConnection(conexion);
            con.Open();
            Ejecutar(con, "ALTER TABLE Usuarios MODIFY DUI VARCHAR(512) NULL");
            Ejecutar(con, "ALTER TABLE Usuarios MODIFY Telefono VARCHAR(512) NULL");
            AgregarColumnaHash(con);
            EliminarIndiceDUI(con);

            using (var leer = new MySqlCommand(
                "SELECT IdUsuario, DUI, Telefono FROM Usuarios", con))
            using (var r = leer.ExecuteReader())
            {
                var filas = new System.Collections.Generic.List<(int Id, string Dui, string Telefono)>();
                while (r.Read())
                    filas.Add((Convert.ToInt32(r["IdUsuario"]),
                        r["DUI"] == DBNull.Value ? null : r["DUI"].ToString(),
                        r["Telefono"] == DBNull.Value ? null : r["Telefono"].ToString()));
                r.Close();

                foreach (var fila in filas)
                {
                    bool duiCifrado = CifradoDatos.EsCifrado(fila.Dui);
                    bool telefonoCifrado = CifradoDatos.EsCifrado(fila.Telefono);
                    string duiPlano = duiCifrado
                        ? CifradoDatos.Descifrar(fila.Dui)
                        : CifradoDatos.NormalizarDUI(fila.Dui);
                    string telefonoPlano = telefonoCifrado
                        ? CifradoDatos.Descifrar(fila.Telefono)
                        : CifradoDatos.NormalizarTelefono(fila.Telefono);

                    using var actualizar = new MySqlCommand(
                        "UPDATE Usuarios SET DUI = @dui, Telefono = @telefono, DUIHash = @duiHash WHERE IdUsuario = @id",
                        con);
                    actualizar.Parameters.AddWithValue("@dui",
                        string.IsNullOrEmpty(duiPlano) ? DBNull.Value :
                        (duiCifrado ? fila.Dui : CifradoDatos.Cifrar(duiPlano)));
                    actualizar.Parameters.AddWithValue("@telefono",
                        string.IsNullOrEmpty(telefonoPlano) ? DBNull.Value :
                        (telefonoCifrado ? fila.Telefono : CifradoDatos.Cifrar(telefonoPlano)));
                    actualizar.Parameters.AddWithValue("@duiHash",
                        string.IsNullOrEmpty(duiPlano) ? DBNull.Value : CifradoDatos.HashBusqueda(duiPlano, "dui"));
                    actualizar.Parameters.AddWithValue("@id", fila.Id);
                    actualizar.ExecuteNonQuery();
                }
            }

            AgregarIndiceDUIHash(con);
        }

        private static void Ejecutar(MySqlConnection con, string sql)
        {
            using var cmd = new MySqlCommand(sql, con);
            cmd.ExecuteNonQuery();
        }

        private static void AgregarColumnaHash(MySqlConnection con)
        {
            using var cmd = new MySqlCommand(@"
                SELECT COUNT(*) FROM information_schema.columns
                WHERE table_schema = DATABASE() AND table_name = 'Usuarios' AND column_name = 'DUIHash'", con);
            if (Convert.ToInt32(cmd.ExecuteScalar()) == 0)
                Ejecutar(con, "ALTER TABLE Usuarios ADD COLUMN DUIHash CHAR(64) NULL");
        }

        private static void EliminarIndiceDUI(MySqlConnection con)
        {
            using var cmd = new MySqlCommand(@"
                SELECT COUNT(*) FROM information_schema.statistics
                WHERE table_schema = DATABASE() AND table_name = 'Usuarios' AND index_name = 'UQ_Usuarios_DUI'",
                con);
            if (Convert.ToInt32(cmd.ExecuteScalar()) > 0)
                Ejecutar(con, "ALTER TABLE Usuarios DROP INDEX UQ_Usuarios_DUI");
        }

        private static void AgregarIndiceDUIHash(MySqlConnection con)
        {
            using var cmd = new MySqlCommand(@"
                SELECT COUNT(*) FROM information_schema.statistics
                WHERE table_schema = DATABASE() AND table_name = 'Usuarios' AND index_name = 'UQ_Usuarios_DUIHash'",
                con);
            if (Convert.ToInt32(cmd.ExecuteScalar()) == 0)
                Ejecutar(con, "ALTER TABLE Usuarios ADD UNIQUE INDEX UQ_Usuarios_DUIHash (DUIHash)");
        }
    }
}
