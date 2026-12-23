using System.Data;
using System.Runtime.CompilerServices;
using Microsoft.Data.SqlClient;
using PerishableCenter.Api.Reportes;

namespace PerishableCenter.Api.Persistencia;

internal sealed class RepositorioReportePedidos(IConfiguration configuracion)
{
    private readonly string cadenaConexion = configuracion.GetConnectionString("ReportePedidos")
        ?? throw new InvalidOperationException("Falta la cadena de conexión ReportePedidos.");

    public async IAsyncEnumerable<FilaReportePedidos> ConsultarPedidosAsync(
        ReportePedidosSolicitud solicitud, [EnumeratorCancellation] CancellationToken ct)
    {
        await using SqlConnection conexion = new(cadenaConexion);
        await using SqlCommand comando = new("dbo.sp_ReportePedidosOptimizado", conexion)
        {
            CommandType = CommandType.StoredProcedure
        };

        comando.Parameters.Add("@FechaInicio", SqlDbType.Date).Value = solicitud.FechaInicio;
        comando.Parameters.Add("@FechaFin", SqlDbType.Date).Value = solicitud.FechaFin;
        comando.Parameters.Add("@IdCliente", SqlDbType.Int).Value = (object?)solicitud.IdCliente ?? DBNull.Value;
        comando.Parameters.Add("@IdCategoria", SqlDbType.Int).Value = (object?)solicitud.IdCategoria ?? DBNull.Value;
        comando.Parameters.Add("@NombreCliente", SqlDbType.VarChar, 150).Value = (object?)solicitud.NombreCliente ?? DBNull.Value;

        await conexion.OpenAsync(ct);
        await using SqlDataReader lector = await comando.ExecuteReaderAsync(ct);
        while (await lector.ReadAsync(ct))
        {
            yield return new FilaReportePedidos(
                lector.GetInt32(0), lector.GetString(1), lector.GetInt32(2), lector.GetString(3),
                lector.GetInt32(4), lector.GetInt32(5), lector.GetString(6), lector.GetString(7),
                lector.GetInt32(8), lector.GetDecimal(9), lector.GetDecimal(10), lector.GetString(11));
        }
    }
}
