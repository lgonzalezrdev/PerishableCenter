namespace PerishableCenter.Api.Reportes;

internal sealed record ReportePedidosSolicitud(
    DateOnly FechaInicio,
    DateOnly FechaFin,
    int? IdCliente,
    int? IdCategoria,
    string? NombreCliente);

internal sealed record FilaReportePedidos(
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
