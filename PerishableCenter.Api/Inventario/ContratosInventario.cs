using PerishableCenter.Dominio.Inventario;

namespace PerishableCenter.Api.Inventario;

internal sealed record GuardarProductoSolicitud(string? Nombre, decimal? Precio, int? Stock);
internal sealed record ProductoRespuesta(int Id, string Nombre, decimal Precio, int Stock);
internal sealed record ExistenciaRespuesta(int ProductoId, int Stock);

internal sealed record RegistrarPedidoSolicitud(IReadOnlyList<DetallePedidoSolicitud?>? Detalles);
internal sealed record DetallePedidoSolicitud(int ProductoId, int Cantidad);
internal sealed record DetallePedidoRespuesta(int ProductoId, int Cantidad, decimal PrecioUnitario);
internal sealed record PedidoRespuesta(
    int Id, DateTimeOffset Fecha, EstadoPedido Estado, IReadOnlyList<DetallePedidoRespuesta> Detalles);

internal sealed record MovimientoRespuesta(
    int Id, int PedidoId, int ProductoId, TipoMovimiento Tipo, int Cantidad, DateTimeOffset Fecha);
