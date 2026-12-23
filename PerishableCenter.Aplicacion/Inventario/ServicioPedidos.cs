using PerishableCenter.Dominio.Inventario;

namespace PerishableCenter.Aplicacion.Inventario;

public sealed record LineaPedido(int ProductoId, int Cantidad);

public sealed record ResultadoRegistroPedido(Pedido? Pedido, string? ErrorDetalles);

public enum ResultadoCambioPedido
{
    Aplicado,
    NoEncontrado,
    EstadoInvalido,
    StockInsuficiente,
    StockFueraDeRango
}

public sealed class ServicioPedidos(IRepositorioPedidos repositorio)
{
    public async Task<ResultadoRegistroPedido> RegistrarPedidoAsync(
        IReadOnlyList<LineaPedido?>? detalles, CancellationToken ct)
    {
        if (detalles is null || detalles.Count == 0)
        {
            return new(null, "Indique al menos un producto.");
        }

        Dictionary<int, int> cantidades = [];
        foreach (LineaPedido? detalle in detalles)
        {
            if (detalle is null || detalle.ProductoId <= 0 || detalle.Cantidad <= 0)
            {
                return new(null, "Cada línea debe indicar un producto y una cantidad positiva.");
            }

            if (!cantidades.TryAdd(detalle.ProductoId, detalle.Cantidad))
            {
                return new(null, "Indique una única línea por producto.");
            }
        }

        Dictionary<int, decimal> precios = await repositorio.ConsultarPreciosAsync(cantidades.Keys.ToArray(), ct);
        if (precios.Count != cantidades.Count)
        {
            return new(null, "Uno o más productos no existen.");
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
        await repositorio.RegistrarPedidoAsync(pedido, ct);
        return new(pedido, null);
    }

    public Task<Pedido?> ConsultarPedidoAsync(int id, CancellationToken ct)
    {
        return repositorio.ConsultarPedidoAsync(id, ct);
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
        await using ITransaccionPedidos transaccion = await repositorio.IniciarTransaccionAsync(ct);
        bool aplicado = await repositorio.IntentarCambiarEstadoAsync(id, EstadoPedido.Pendiente, nuevoEstado, ct);
        bool confirmar = nuevoEstado == EstadoPedido.Confirmado;
        bool restituir = false;
        if (!aplicado && !confirmar)
        {
            aplicado = await repositorio.IntentarCambiarEstadoAsync(id, EstadoPedido.Confirmado, nuevoEstado, ct);
            restituir = aplicado;
        }

        if (!aplicado)
        {
            EstadoPedido? estadoActual = await repositorio.ConsultarEstadoAsync(id, ct);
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
                return resultado;
            }
        }

        await transaccion.ConfirmarAsync(ct);
        return ResultadoCambioPedido.Aplicado;
    }

    private async Task<ResultadoCambioPedido> AplicarMovimientosAsync(int pedidoId, bool confirmar, CancellationToken ct)
    {
        // Los pedidos con productos en común adquieren sus bloqueos en el mismo orden.
        List<DetallePedido> detalles = await repositorio.ConsultarDetallesAsync(pedidoId, ct);
        List<MovimientoInventario> movimientos = [];
        DateTimeOffset fecha = DateTimeOffset.UtcNow;
        TipoMovimiento tipo = confirmar ? TipoMovimiento.Salida : TipoMovimiento.Restitucion;
        foreach (DetallePedido detalle in detalles.OrderBy(detalle => detalle.ProductoId))
        {
            int cantidad = detalle.Cantidad;
            int ajuste = confirmar ? -cantidad : cantidad;
            if (!await repositorio.IntentarAjustarStockAsync(detalle.ProductoId, ajuste, ct))
            {
                return confirmar ? ResultadoCambioPedido.StockInsuficiente : ResultadoCambioPedido.StockFueraDeRango;
            }

            movimientos.Add(new MovimientoInventario
            {
                PedidoId = pedidoId,
                ProductoId = detalle.ProductoId,
                Tipo = tipo,
                Cantidad = ajuste,
                Fecha = fecha
            });
        }

        await repositorio.RegistrarMovimientosAsync(movimientos, ct);
        return ResultadoCambioPedido.Aplicado;
    }
}
