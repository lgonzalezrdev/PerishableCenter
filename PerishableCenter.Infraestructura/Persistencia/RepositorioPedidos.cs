using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using PerishableCenter.Aplicacion.Inventario;
using PerishableCenter.Dominio.Inventario;

namespace PerishableCenter.Infraestructura.Persistencia;

internal sealed class RepositorioPedidos(InventarioDbContext db) : IRepositorioPedidos
{
    public Task<Dictionary<int, decimal>> ConsultarPreciosAsync(int[] productosIds, CancellationToken ct)
    {
        return db.Productos.Where(producto => productosIds.Contains(producto.Id))
            .ToDictionaryAsync(producto => producto.Id, producto => producto.Precio, ct);
    }

    public async Task RegistrarPedidoAsync(Pedido pedido, CancellationToken ct)
    {
        db.Pedidos.Add(pedido);
        await db.SaveChangesAsync(ct);
    }

    public Task<Pedido?> ConsultarPedidoAsync(int id, CancellationToken ct)
    {
        return db.Pedidos.AsNoTracking().Include(pedido => pedido.Detalles)
            .SingleOrDefaultAsync(pedido => pedido.Id == id, ct);
    }

    public async Task<ITransaccionPedidos> IniciarTransaccionAsync(CancellationToken ct)
    {
        return new TransaccionPedidos(await db.Database.BeginTransactionAsync(ct));
    }

    public async Task<bool> IntentarCambiarEstadoAsync(
        int id, EstadoPedido estadoEsperado, EstadoPedido nuevoEstado, CancellationToken ct)
    {
        // La actualización condicional serializa los cambios sobre el mismo pedido.
        int filas = await db.Pedidos.Where(pedido => pedido.Id == id && pedido.Estado == estadoEsperado)
            .ExecuteUpdateAsync(cambios => cambios.SetProperty(pedido => pedido.Estado, nuevoEstado), ct);
        return filas == 1;
    }

    public Task<EstadoPedido?> ConsultarEstadoAsync(int id, CancellationToken ct)
    {
        return db.Pedidos.Where(pedido => pedido.Id == id)
            .Select(pedido => (EstadoPedido?)pedido.Estado)
            .SingleOrDefaultAsync(ct);
    }

    public Task<List<DetallePedido>> ConsultarDetallesAsync(int pedidoId, CancellationToken ct)
    {
        return db.DetallesPedido.AsNoTracking().Where(detalle => detalle.PedidoId == pedidoId).ToListAsync(ct);
    }

    public async Task<bool> IntentarAjustarStockAsync(int productoId, int ajuste, CancellationToken ct)
    {
        IQueryable<Producto> producto = db.Productos.Where(producto => producto.Id == productoId);
        IQueryable<Producto> stockValido = ajuste < 0
            ? producto.Where(producto => producto.Stock >= -ajuste)
            : producto.Where(producto => producto.Stock <= int.MaxValue - ajuste);

        int filas = await stockValido.ExecuteUpdateAsync(
            cambios => cambios.SetProperty(producto => producto.Stock, producto => producto.Stock + ajuste), ct);
        return filas == 1;
    }

    public async Task RegistrarMovimientosAsync(List<MovimientoInventario> movimientos, CancellationToken ct)
    {
        db.MovimientosInventario.AddRange(movimientos);
        await db.SaveChangesAsync(ct);
    }

    private sealed class TransaccionPedidos(IDbContextTransaction transaccion) : ITransaccionPedidos
    {
        public Task ConfirmarAsync(CancellationToken ct) => transaccion.CommitAsync(ct);

        public ValueTask DisposeAsync() => transaccion.DisposeAsync();
    }
}
