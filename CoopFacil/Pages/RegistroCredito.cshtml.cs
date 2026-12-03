using System;
using System.Linq;
using CoopFacil.Compat;
using System.Configuration;
using MySqlConnector;
using System.Web.UI;
using CoopFacil.Helpers;

namespace CoopFacil.Pages
{
    public partial class RegistroCredito : PaginaWeb
    {
        private string conexionStr = ConfigurationManager.ConnectionStrings["CoopFacilDB"]?.ConnectionString;

        protected void Page_Load(object sender, EventArgs e)
        {
            if (!TryObtenerIdUsuarioSesion(out _))
            {
                Response.Redirect("../Default.aspx");
                return;
            }

            if (!IsPostBack)
            {
                if (VerificarCuentaExistente()) return;
                CargarDatosPrevios();
            }
        }

        private bool TryObtenerIdUsuarioSesion(out int idUsuario)
        {
            return int.TryParse(Session["IdUsuario"]?.ToString(), out idUsuario) && idUsuario > 0;
        }

        private void MostrarError(string mensaje)
        {
            pnlError.Visible = true;
            litError.Text = System.Net.WebUtility.HtmlEncode(mensaje);
        }

        private bool VerificarCuentaExistente()
        {
            if (!TryObtenerIdUsuarioSesion(out int idUsuario)) return false;
            bool tieneCuentaSesion = Session["TieneCuentaAhorro"] != null && (bool)Session["TieneCuentaAhorro"];

            if (tieneCuentaSesion)
            {
                Response.Redirect("CuentaAhorro.aspx");
                return true;
            }

            if (!string.IsNullOrEmpty(conexionStr))
            {
                using var con = new MySqlConnection(conexionStr);
                con.Open();
                using var cmd = new MySqlCommand(
                    "SELECT TieneCuentaAhorro, NumeroCuenta, DUI FROM Usuarios WHERE IdUsuario = @IdUsuario", con);
                cmd.Parameters.AddWithValue("@IdUsuario", idUsuario);
                using var reader = cmd.ExecuteReader();
                if (reader.Read() && reader["TieneCuentaAhorro"] != DBNull.Value &&
                    Convert.ToBoolean(reader["TieneCuentaAhorro"]))
                {
                    string numCuenta = reader["NumeroCuenta"] != DBNull.Value ? reader["NumeroCuenta"].ToString() : "";
                    string duiBD = reader["DUI"] != DBNull.Value
                        ? CifradoDatos.Descifrar(reader["DUI"].ToString())
                        : "";

                    Session["TieneCuentaAhorro"] = true;
                    if (!string.IsNullOrEmpty(numCuenta)) Session["NumeroCuentaAhorro"] = numCuenta;
                    if (!string.IsNullOrEmpty(duiBD)) Session["ClienteDUI"] = duiBD;

                    Response.Redirect("CuentaAhorro.aspx");
                    return true;
                }
            }

            return false;
        }

        private void CargarDatosPrevios()
        {
            string duiSesion = Session["ClienteDUI"] as string ?? Session["UsuarioDUI"] as string;
            if (!string.IsNullOrEmpty(duiSesion) && string.IsNullOrEmpty(txtDUI.Text))
            {
                txtDUI.Text = duiSesion;
            }

            string nombreSesion = Session["ClienteNombreCompleto"] as string ?? Session["UsuarioNombre"] as string;
            if (!string.IsNullOrEmpty(nombreSesion))
            {
                string[] partes = nombreSesion.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (partes.Length >= 2 && string.IsNullOrEmpty(txtNombres.Text))
                {
                    txtNombres.Text = partes[0];
                    txtApellidos.Text = partes[partes.Length - 1];
                }
                else if (string.IsNullOrEmpty(txtNombres.Text))
                {
                    txtNombres.Text = nombreSesion;
                }
            }
        }

        protected void btnCrearCuenta_Click(object sender, EventArgs e)
        {
            if (!TryObtenerIdUsuarioSesion(out int idUsuario))
            {
                Response.Redirect("../Default.aspx");
                return;
            }

            if (string.IsNullOrWhiteSpace(txtNombres.Text) ||
                string.IsNullOrWhiteSpace(txtApellidos.Text) ||
                string.IsNullOrWhiteSpace(txtDUI.Text) ||
                string.IsNullOrWhiteSpace(txtFechaNacimiento.Text))
            {
                pnlError.Visible = true;
                litError.Text = "Por favor, completa todos los campos requeridos.";
                return;
            }

            if (string.IsNullOrEmpty(conexionStr))
            {
                MostrarError("No hay conexión configurada con la base de datos.");
                return;
            }

            string nombreCompleto = "";
            string correo = "";
            string dui = "";
            string numeroCuenta = "";
            bool usuarioExiste;
            bool tieneCuenta = false;
            using (var con = new MySqlConnection(conexionStr))
            {
                con.Open();
                using var tx = con.BeginTransaction();

                using (var buscar = new MySqlCommand(@"
                    SELECT NombreCompleto, Email, NumeroCuenta, DUI, TieneCuentaAhorro
                    FROM Usuarios WHERE IdUsuario = @IdUsuario FOR UPDATE", con, tx))
                {
                    buscar.Parameters.AddWithValue("@IdUsuario", idUsuario);
                    using var reader = buscar.ExecuteReader();
                    usuarioExiste = reader.Read();
                    if (usuarioExiste)
                    {
                        nombreCompleto = reader["NombreCompleto"].ToString();
                        correo = reader["Email"].ToString();
                        numeroCuenta = reader["NumeroCuenta"] == DBNull.Value ? "" : reader["NumeroCuenta"].ToString();
                        tieneCuenta = reader["TieneCuentaAhorro"] != DBNull.Value &&
                            Convert.ToBoolean(reader["TieneCuentaAhorro"]);
                        dui = reader["DUI"] == DBNull.Value
                            ? ""
                            : CifradoDatos.Descifrar(reader["DUI"].ToString());
                    }
                }

                if (!usuarioExiste)
                {
                    tx.Rollback();
                    MostrarError("No se encontró la cuenta del usuario autenticado.");
                    return;
                }

                if (tieneCuenta)
                {
                    tx.Rollback();
                    Response.Redirect("CuentaAhorro.aspx");
                    return;
                }

                if (string.IsNullOrWhiteSpace(numeroCuenta))
                    numeroCuenta = BancoDatos.GenerarNumeroCuentaUnico(con, tx);

                if (string.IsNullOrWhiteSpace(dui))
                    dui = CifradoDatos.NormalizarDUI(txtDUI.Text);

                if (new string(dui.Where(char.IsDigit).ToArray()).Length != 9)
                {
                    tx.Rollback();
                    MostrarError("El DUI debe tener 9 dígitos.");
                    return;
                }

                string duiHash = CifradoDatos.HashBusqueda(dui, "dui");
                using var actualizar = new MySqlCommand(@"
                    UPDATE Usuarios
                    SET TieneCuentaAhorro = 1, NumeroCuenta = @NumeroCuenta,
                        DUI = CASE WHEN DUI IS NULL AND NULLIF(@DUI, '') IS NOT NULL THEN @DUI ELSE DUI END,
                        DUIHash = CASE WHEN DUIHash IS NULL AND NULLIF(@DUIHash, '') IS NOT NULL THEN @DUIHash ELSE DUIHash END
                    WHERE IdUsuario = @IdUsuario AND TieneCuentaAhorro = 0", con, tx);
                actualizar.Parameters.AddWithValue("@NumeroCuenta", numeroCuenta);
                actualizar.Parameters.AddWithValue("@DUI", CifradoDatos.Cifrar(dui));
                actualizar.Parameters.AddWithValue("@DUIHash", duiHash);
                actualizar.Parameters.AddWithValue("@IdUsuario", idUsuario);

                if (actualizar.ExecuteNonQuery() != 1)
                {
                    tx.Rollback();
                    MostrarError("No se pudo abrir la cuenta. Actualiza la página e inténtalo de nuevo.");
                    return;
                }

                tx.Commit();
            }

            RepositorioBanco.AsociarIdentificadores(dui, correo, nombreCompleto);
            RepositorioBanco.RegistrarCuentaAhorro(dui, numeroCuenta);
            var socio = RepositorioBanco.ObtenerOcrear(dui, nombreCompleto);
            socio.TieneCuentaAhorro = true;
            socio.NumeroCuenta = numeroCuenta;

            Session["ClienteNombreCompleto"] = nombreCompleto;
            Session["ClienteDUI"] = dui;
            Session["UsuarioNombre"] = nombreCompleto;
            Session["UsuarioDUI"] = dui;
            Session["NumeroCuentaAhorro"] = numeroCuenta;
            Session["TieneCuentaAhorro"] = true;
            Session["ListaCreditos"] = socio.Creditos;

            Response.Redirect("CuentaAhorro.aspx");
        }
    }
}