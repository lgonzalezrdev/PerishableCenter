using PerishableCenter.Dominio.Inventario;

namespace PerishableCenter.Aplicacion.Inventario;

public interface IRepositorioPedidos
{
    Task<Dictionary<int, decimal>> ConsultarPreciosAsync(int[] productosIds, CancellationToken ct);
    Task RegistrarPedidoAsync(Pedido pedido, CancellationToken ct);
    Task<Pedido?> ConsultarPedidoAsync(int id, CancellationToken ct);
    Task<ITransaccionPedidos> IniciarTransaccionAsync(CancellationToken ct);
    Task<bool> IntentarCambiarEstadoAsync(int id, EstadoPedido estadoEsperado, EstadoPedido nuevoEstado, CancellationToken ct);
    Task<EstadoPedido?> ConsultarEstadoAsync(int id, CancellationToken ct);
    Task<List<DetallePedido>> ConsultarDetallesAsync(int pedidoId, CancellationToken ct);
    Task<bool> IntentarAjustarStockAsync(int productoId, int ajuste, CancellationToken ct);
    Task RegistrarMovimientosAsync(List<MovimientoInventario> movimientos, CancellationToken ct);
}

// Liberar una transacción sin confirmarla revierte los cambios realizados.
public interface ITransaccionPedidos : IAsyncDisposable
{
    Task ConfirmarAsync(CancellationToken ct);
}
