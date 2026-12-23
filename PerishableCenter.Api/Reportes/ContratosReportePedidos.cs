namespace PerishableCenter.Api.Reportes;

internal sealed record ReportePedidosSolicitud(
    DateOnly FechaInicio,
    DateOnly FechaFin,
    int? IdCliente,
    int? IdCategoria,
    string? NombreCliente);
