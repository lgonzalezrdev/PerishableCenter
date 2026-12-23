using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using PerishableCenter.Api.Persistencia;

namespace PerishableCenter.Api.Inventario;

internal enum ResultadoCambioPedido
{
    Aplicado,
    NoEncontrado,
    EstadoInvalido,
    StockInsuficiente,
    StockFueraDeRango
}

internal sealed class ServicioPedidos(InventarioDbContext db)
{
    public async Task<Pedido?> RegistrarPedidoAsync(Dictionary<int, int> cantidades, CancellationToken ct)
    {
        int[] productosIds = cantidades.Keys.ToArray();
        Dictionary<int, decimal> precios = await db.Productos
            .Where(producto => productosIds.Contains(producto.Id))
            .ToDictionaryAsync(producto => producto.Id, producto => producto.Precio, ct);
        if (precios.Count != cantidades.Count)
        {
            return null;
        }

        Pedido pedido = new()
        {
            Estado = EstadoPedido.Pendiente,
            Fecha = DateTimeOffset.UtcNow,
            Detalles = cantidades.OrderBy(linea => linea.Key)
                .Select(linea => new DetallePedido
                {
                    ProductoId = linea.Key,
                    Cantidad = linea.Value,
                    PrecioUnitario = precios[linea.Key]
                }).ToList()
        };
        db.Pedidos.Add(pedido);
        await db.SaveChangesAsync(ct);
        return pedido;
    }

    public Task<ResultadoCambioPedido> ConfirmarPedidoAsync(int id, CancellationToken ct)
    {
        return CambiarEstadoAsync(id, EstadoPedido.Confirmado, ct);
    }

    public Task<ResultadoCambioPedido> CancelarPedidoAsync(int id, CancellationToken ct)
    {
        return CambiarEstadoAsync(id, EstadoPedido.Cancelado, ct);
    }

    private async Task<ResultadoCambioPedido> CambiarEstadoAsync(
        int id, EstadoPedido nuevoEstado, CancellationToken ct)
    {
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(ct);

        IQueryable<Pedido> pedido = db.Pedidos.Where(pedido => pedido.Id == id);
        // La actualización condicional serializa los cambios sobre el mismo pedido.
        int filas = await pedido.Where(pedido => pedido.Estado == EstadoPedido.Pendiente)
            .ExecuteUpdateAsync(cambios => cambios.SetProperty(pedido => pedido.Estado, nuevoEstado), ct);

        bool confirmar = nuevoEstado == EstadoPedido.Confirmado;
        bool restituir = false;
        if (filas == 0 && !confirmar)
        {
            filas = await pedido.Where(pedido => pedido.Estado == EstadoPedido.Confirmado)
                .ExecuteUpdateAsync(cambios => cambios.SetProperty(pedido => pedido.Estado, nuevoEstado), ct);
            restituir = filas == 1;
        }

        if (filas == 0)
        {
            EstadoPedido? estadoActual = await pedido.Select(pedido => (EstadoPedido?)pedido.Estado)
                .SingleOrDefaultAsync(ct);
            return estadoActual switch
            {
                null => ResultadoCambioPedido.NoEncontrado,
                _ when estadoActual == nuevoEstado => ResultadoCambioPedido.Aplicado,
                _ => ResultadoCambioPedido.EstadoInvalido
            };
        }

        if (confirmar || restituir)
        {
            ResultadoCambioPedido resultado = await AplicarMovimientosAsync(id, confirmar, ct);
            if (resultado != ResultadoCambioPedido.Aplicado)
            {
                await transaction.RollbackAsync(ct);
                return resultado;
            }
        }

        await transaction.CommitAsync(ct);
        return ResultadoCambioPedido.Aplicado;
    }

    private async Task<ResultadoCambioPedido> AplicarMovimientosAsync(int pedidoId, bool confirmar, CancellationToken ct)
    {
        // Los pedidos con productos en común adquieren sus bloqueos en el mismo orden.
        List<DetallePedido> detalles = await db.DetallesPedido.AsNoTracking()
            .Where(detalle => detalle.PedidoId == pedidoId)
            .OrderBy(detalle => detalle.ProductoId)
            .ToListAsync(ct);
        DateTimeOffset fecha = DateTimeOffset.UtcNow;
        TipoMovimiento tipo = confirmar ? TipoMovimiento.Salida : TipoMovimiento.Restitucion;
        foreach (DetallePedido detalle in detalles)
        {
            int cantidad = detalle.Cantidad;
            int ajuste = confirmar ? -cantidad : cantidad;
            IQueryable<Producto> producto = db.Productos.Where(producto => producto.Id == detalle.ProductoId);
            IQueryable<Producto> stockValido = confirmar
                ? producto.Where(producto => producto.Stock >= cantidad)
                : producto.Where(producto => producto.Stock <= int.MaxValue - cantidad);

            int filas = await stockValido.ExecuteUpdateAsync(
                cambios => cambios.SetProperty(producto => producto.Stock, producto => producto.Stock + ajuste), ct);
            if (filas == 0)
            {
                return confirmar ? ResultadoCambioPedido.StockInsuficiente : ResultadoCambioPedido.StockFueraDeRango;
            }

            db.MovimientosInventario.Add(new MovimientoInventario
            {
                PedidoId = pedidoId,
                ProductoId = detalle.ProductoId,
                Tipo = tipo,
                Cantidad = ajuste,
                Fecha = fecha
            });
        }

        await db.SaveChangesAsync(ct);
        return ResultadoCambioPedido.Aplicado;
    }
}
