namespace PerishableCenter.Aplicacion.Reportes;

public interface IRepositorioReportePedidos
{
    IAsyncEnumerable<FilaReportePedidos> ConsultarPedidosAsync(FiltroReportePedidos filtro, CancellationToken ct);
}

public sealed record FiltroReportePedidos(
    DateOnly FechaInicio,
    DateOnly FechaFin,
    int? IdCliente,
    int? IdCategoria,
    string? NombreCliente);

public sealed record FilaReportePedidos(
    int IdPedido,
    string FechaPedido,
    int IdCliente,
    string NombreCliente,
    int IdDetalle,
    int IdProducto,
    string Producto,
    string Categoria,
    int Cantidad,
    decimal PrecioUnitario,
    decimal Total,
    string Periodo);
