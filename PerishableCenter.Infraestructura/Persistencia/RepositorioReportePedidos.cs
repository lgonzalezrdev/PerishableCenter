using System.Data;
using System.Runtime.CompilerServices;
using Microsoft.Data.SqlClient;
using PerishableCenter.Aplicacion.Reportes;

namespace PerishableCenter.Infraestructura.Persistencia;

internal sealed class RepositorioReportePedidos(string cadenaConexion) : IRepositorioReportePedidos
{
    public async IAsyncEnumerable<FilaReportePedidos> ConsultarPedidosAsync(
        FiltroReportePedidos filtro, [EnumeratorCancellation] CancellationToken ct)
    {
        await using SqlConnection conexion = new(cadenaConexion);
        await using SqlCommand comando = new("dbo.sp_ReportePedidosOptimizado", conexion)
        {
            CommandType = CommandType.StoredProcedure
        };

        comando.Parameters.Add("@FechaInicio", SqlDbType.Date).Value = filtro.FechaInicio;
        comando.Parameters.Add("@FechaFin", SqlDbType.Date).Value = filtro.FechaFin;
        comando.Parameters.Add("@IdCliente", SqlDbType.Int).Value = (object?)filtro.IdCliente ?? DBNull.Value;
        comando.Parameters.Add("@IdCategoria", SqlDbType.Int).Value = (object?)filtro.IdCategoria ?? DBNull.Value;
        comando.Parameters.Add("@NombreCliente", SqlDbType.VarChar, 150).Value = (object?)filtro.NombreCliente ?? DBNull.Value;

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
