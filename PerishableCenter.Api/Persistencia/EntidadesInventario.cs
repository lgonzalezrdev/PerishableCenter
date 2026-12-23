namespace PerishableCenter.Api.Persistencia;

internal sealed class Producto
{
    public int Id { get; set; }
    public required string Nombre { get; set; }
    public decimal Precio { get; set; }
    public int Stock { get; set; }
}

internal enum EstadoPedido
{
    Pendiente,
    Confirmado,
    Cancelado
}

internal sealed class Pedido
{
    public int Id { get; set; }
    public DateTimeOffset Fecha { get; set; }
    public EstadoPedido Estado { get; set; }
    public List<DetallePedido> Detalles { get; set; } = [];
}

internal sealed class DetallePedido
{
    public int PedidoId { get; set; }
    public int ProductoId { get; set; }
    public int Cantidad { get; set; }
    public decimal PrecioUnitario { get; set; }
}

internal enum TipoMovimiento
{
    Salida,
    Restitucion
}

internal sealed class MovimientoInventario
{
    public int Id { get; set; }
    public int PedidoId { get; set; }
    public int ProductoId { get; set; }
    public TipoMovimiento Tipo { get; set; }
    public int Cantidad { get; set; }
    public DateTimeOffset Fecha { get; set; }
}
