using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PerishableCenter.Api.Persistencia;

namespace PerishableCenter.Api.Inventario;

internal static class InventarioEndpoints
{
    public static void MapInventario(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder productos = endpoints.MapGroup("/productos");
        productos.MapGet("", ConsultarProductosAsync);
        productos.MapGet("/{id:int}", ConsultarProductoAsync);
        productos.MapPost("", RegistrarProductoAsync);
        productos.MapPut("/{id:int}", ActualizarProductoAsync);

        RouteGroupBuilder pedidos = endpoints.MapGroup("/pedidos");
        pedidos.MapPost("", RegistrarPedidoAsync);
        pedidos.MapGet("/{id:int}", ConsultarPedidoAsync);
        pedidos.MapPost("/{id:int}/confirmar", ConfirmarPedidoAsync);
        pedidos.MapPost("/{id:int}/cancelar", CancelarPedidoAsync);

        RouteGroupBuilder inventario = endpoints.MapGroup("/inventario");
        inventario.MapGet("/existencias/{productoId:int}", ConsultarExistenciaAsync);
        inventario.MapGet("/movimientos", ConsultarMovimientosAsync);
    }

    private static async Task<IResult> ConsultarProductosAsync(InventarioDbContext db, CancellationToken ct)
    {
        List<ProductoRespuesta> productos = await db.Productos.OrderBy(producto => producto.Id)
            .Select(producto => new ProductoRespuesta(producto.Id, producto.Nombre, producto.Precio, producto.Stock))
            .ToListAsync(ct);
        return Results.Ok(productos);
    }

    private static async Task<IResult> ConsultarProductoAsync(int id, InventarioDbContext db, CancellationToken ct)
    {
        ProductoRespuesta? producto = await db.Productos.Where(producto => producto.Id == id)
            .Select(producto => new ProductoRespuesta(producto.Id, producto.Nombre, producto.Precio, producto.Stock))
            .SingleOrDefaultAsync(ct);
        return producto is null ? Results.NotFound() : Results.Ok(producto);
    }

    private static async Task<IResult> RegistrarProductoAsync(
        GuardarProductoSolicitud solicitud, InventarioDbContext db, CancellationToken ct)
    {
        if (ValidarProducto(solicitud) is IResult error)
        {
            return error;
        }

        Producto producto = new()
        {
            Nombre = solicitud.Nombre!.Trim(),
            Precio = solicitud.Precio!.Value,
            Stock = solicitud.Stock!.Value
        };
        db.Productos.Add(producto);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/productos/{producto.Id}",
            new ProductoRespuesta(producto.Id, producto.Nombre, producto.Precio, producto.Stock));
    }

    private static async Task<IResult> ActualizarProductoAsync(
        int id, GuardarProductoSolicitud solicitud, InventarioDbContext db, CancellationToken ct)
    {
        if (ValidarProducto(solicitud) is IResult error)
        {
            return error;
        }

        string nombre = solicitud.Nombre!.Trim();
        decimal precio = solicitud.Precio!.Value;
        int stock = solicitud.Stock!.Value;
        int filas = await db.Productos.Where(producto => producto.Id == id).ExecuteUpdateAsync(
            cambios => cambios.SetProperty(producto => producto.Nombre, nombre)
                .SetProperty(producto => producto.Precio, precio)
                .SetProperty(producto => producto.Stock, stock), ct);
        return filas == 0 ? Results.NotFound() : Results.Ok(new ProductoRespuesta(id, nombre, precio, stock));
    }

    private static IResult? ValidarProducto(GuardarProductoSolicitud solicitud)
    {
        string? nombre = solicitud.Nombre?.Trim();
        if (string.IsNullOrEmpty(nombre) || nombre.Length > 150)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["nombre"] = ["Indique un nombre de hasta 150 caracteres."]
            });
        }

        if (solicitud.Precio is not decimal precio || precio < 0 || precio > 9_999_999_999_999_999.99m
            || decimal.Round(precio, 2) != precio)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["precio"] = ["Indique un precio no negativo, con hasta 16 dígitos enteros y 2 decimales."]
            });
        }

        if (solicitud.Stock is null or < 0)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["stock"] = ["Indique un stock entero no negativo."]
            });
        }

        return null;
    }

    private static async Task<IResult> RegistrarPedidoAsync(
        RegistrarPedidoSolicitud solicitud, ServicioPedidos servicio, CancellationToken ct)
    {
        if (solicitud.Detalles is null || solicitud.Detalles.Count == 0)
        {
            return ErrorDetalles("Indique al menos un producto.");
        }

        Dictionary<int, int> cantidades = [];
        foreach (DetallePedidoSolicitud? detalle in solicitud.Detalles)
        {
            if (detalle is null || detalle.ProductoId <= 0 || detalle.Cantidad <= 0)
            {
                return ErrorDetalles("Cada línea debe indicar un producto y una cantidad positiva.");
            }

            if (!cantidades.TryAdd(detalle.ProductoId, detalle.Cantidad))
            {
                return ErrorDetalles("Indique una única línea por producto.");
            }
        }

        Pedido? pedido = await servicio.RegistrarPedidoAsync(cantidades, ct);
        return pedido is null
            ? ErrorDetalles("Uno o más productos no existen.")
            : Results.Created($"/pedidos/{pedido.Id}", CrearPedidoRespuesta(pedido));
    }

    private static async Task<IResult> ConsultarPedidoAsync(int id, InventarioDbContext db, CancellationToken ct)
    {
        Pedido? pedido = await db.Pedidos.AsNoTracking()
            .Include(pedido => pedido.Detalles)
            .SingleOrDefaultAsync(pedido => pedido.Id == id, ct);
        return pedido is null ? Results.NotFound() : Results.Ok(CrearPedidoRespuesta(pedido));
    }

    private static async Task<IResult> ConfirmarPedidoAsync(int id, ServicioPedidos servicio, CancellationToken ct)
    {
        return ResponderCambio(await servicio.ConfirmarPedidoAsync(id, ct));
    }

    private static async Task<IResult> CancelarPedidoAsync(int id, ServicioPedidos servicio, CancellationToken ct)
    {
        return ResponderCambio(await servicio.CancelarPedidoAsync(id, ct));
    }

    private static async Task<IResult> ConsultarExistenciaAsync(
        int productoId, InventarioDbContext db, CancellationToken ct)
    {
        ExistenciaRespuesta? existencia = await db.Productos.Where(producto => producto.Id == productoId)
            .Select(producto => new ExistenciaRespuesta(producto.Id, producto.Stock))
            .SingleOrDefaultAsync(ct);
        return existencia is null ? Results.NotFound() : Results.Ok(existencia);
    }

    private static async Task<IResult> ConsultarMovimientosAsync(
        int? productoId, int? pedidoId, InventarioDbContext db, CancellationToken ct)
    {
        IQueryable<MovimientoInventario> consulta = db.MovimientosInventario;
        if (productoId.HasValue)
        {
            consulta = consulta.Where(movimiento => movimiento.ProductoId == productoId);
        }

        if (pedidoId.HasValue)
        {
            consulta = consulta.Where(movimiento => movimiento.PedidoId == pedidoId);
        }

        List<MovimientoRespuesta> movimientos = await consulta.OrderBy(movimiento => movimiento.Id)
            .Select(movimiento => new MovimientoRespuesta(movimiento.Id, movimiento.PedidoId, movimiento.ProductoId,
                movimiento.Tipo, movimiento.Cantidad, movimiento.Fecha))
            .ToListAsync(ct);
        return Results.Ok(movimientos);
    }

    private static PedidoRespuesta CrearPedidoRespuesta(Pedido pedido)
    {
        return new PedidoRespuesta(pedido.Id, pedido.Fecha, pedido.Estado, pedido.Detalles
            .OrderBy(detalle => detalle.ProductoId)
            .Select(detalle => new DetallePedidoRespuesta(detalle.ProductoId, detalle.Cantidad, detalle.PrecioUnitario))
            .ToList());
    }

    private static IResult ErrorDetalles(string mensaje)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["detalles"] = [mensaje] });
    }

    private static IResult ResponderCambio(ResultadoCambioPedido resultado)
    {
        return resultado switch
        {
            ResultadoCambioPedido.Aplicado => Results.NoContent(),
            ResultadoCambioPedido.NoEncontrado => Results.NotFound(),
            ResultadoCambioPedido.EstadoInvalido => Results.Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "El estado del pedido no permite esta operación."
            }),
            ResultadoCambioPedido.StockInsuficiente => Results.Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Stock insuficiente para confirmar el pedido."
            }),
            ResultadoCambioPedido.StockFueraDeRango => Results.Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "La restitución excede el stock máximo permitido."
            }),
            _ => throw new ArgumentOutOfRangeException(nameof(resultado))
        };
    }
}
