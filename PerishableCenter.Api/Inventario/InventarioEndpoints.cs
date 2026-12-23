using Microsoft.AspNetCore.Mvc;
using PerishableCenter.Aplicacion.Inventario;
using PerishableCenter.Dominio.Inventario;

namespace PerishableCenter.Api.Inventario;

internal static class InventarioEndpoints
{
    public static void MapInventario(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder productos = endpoints.MapGroup("/productos").WithTags("Productos");
        productos.MapGet("", ConsultarProductosAsync).Produces<List<ProductoRespuesta>>();
        productos.MapGet("/{id:int}", ConsultarProductoAsync).Produces<ProductoRespuesta>().Produces(404);
        productos.MapPost("", RegistrarProductoAsync).Produces<ProductoRespuesta>(201).ProducesValidationProblem();
        productos.MapPut("/{id:int}", ActualizarProductoAsync)
            .Produces<ProductoRespuesta>().Produces(404).ProducesValidationProblem();

        RouteGroupBuilder pedidos = endpoints.MapGroup("/pedidos").WithTags("Pedidos");
        pedidos.MapPost("", RegistrarPedidoAsync).Produces<PedidoRespuesta>(201).ProducesValidationProblem();
        pedidos.MapGet("/{id:int}", ConsultarPedidoAsync).Produces<PedidoRespuesta>().Produces(404);
        pedidos.MapPost("/{id:int}/confirmar", ConfirmarPedidoAsync)
            .Produces(204).Produces(404).Produces<ProblemDetails>(409);
        pedidos.MapPost("/{id:int}/cancelar", CancelarPedidoAsync)
            .Produces(204).Produces(404).Produces<ProblemDetails>(409);

        RouteGroupBuilder inventario = endpoints.MapGroup("/inventario").WithTags("Inventario");
        inventario.MapGet("/existencias/{productoId:int}", ConsultarExistenciaAsync)
            .Produces<ExistenciaRespuesta>().Produces(404);
        inventario.MapGet("/movimientos", ConsultarMovimientosAsync).Produces<List<MovimientoRespuesta>>();
    }

    private static async Task<IResult> ConsultarProductosAsync(IRepositorioInventario inventario, CancellationToken ct)
    {
        List<Producto> productos = await inventario.ConsultarProductosAsync(ct);
        return Results.Ok(productos.ConvertAll(CrearProductoRespuesta));
    }

    private static async Task<IResult> ConsultarProductoAsync(int id, IRepositorioInventario inventario, CancellationToken ct)
    {
        Producto? producto = await inventario.ConsultarProductoAsync(id, ct);
        return producto is null ? Results.NotFound() : Results.Ok(CrearProductoRespuesta(producto));
    }

    private static async Task<IResult> RegistrarProductoAsync(
        GuardarProductoSolicitud solicitud, ServicioProductos servicio, CancellationToken ct)
    {
        ResultadoGuardarProducto resultado = await servicio.GuardarProductoAsync(
            null, solicitud.Nombre, solicitud.Precio, solicitud.Stock, ct);
        return resultado.Producto is Producto producto
            ? Results.Created($"/productos/{producto.Id}", CrearProductoRespuesta(producto))
            : ErrorValidacion(resultado.Error!.Campo, resultado.Error.Mensaje);
    }

    private static async Task<IResult> ActualizarProductoAsync(
        int id, GuardarProductoSolicitud solicitud, ServicioProductos servicio, CancellationToken ct)
    {
        ResultadoGuardarProducto resultado = await servicio.GuardarProductoAsync(
            id, solicitud.Nombre, solicitud.Precio, solicitud.Stock, ct);
        return resultado switch
        {
            { Error: ErrorProducto error } => ErrorValidacion(error.Campo, error.Mensaje),
            { Producto: Producto producto } => Results.Ok(CrearProductoRespuesta(producto)),
            _ => Results.NotFound()
        };
    }

    private static async Task<IResult> RegistrarPedidoAsync(
        RegistrarPedidoSolicitud solicitud, ServicioPedidos servicio, CancellationToken ct)
    {
        LineaPedido?[]? detalles = solicitud.Detalles?
            .Select(detalle => detalle is null ? null : new LineaPedido(detalle.ProductoId, detalle.Cantidad))
            .ToArray();
        ResultadoRegistroPedido resultado = await servicio.RegistrarPedidoAsync(detalles, ct);
        return resultado.Pedido is Pedido pedido
            ? Results.Created($"/pedidos/{pedido.Id}", CrearPedidoRespuesta(pedido))
            : ErrorValidacion("detalles", resultado.ErrorDetalles!);
    }

    private static async Task<IResult> ConsultarPedidoAsync(int id, ServicioPedidos servicio, CancellationToken ct)
    {
        Pedido? pedido = await servicio.ConsultarPedidoAsync(id, ct);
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
        int productoId, IRepositorioInventario inventario, CancellationToken ct)
    {
        Existencia? existencia = await inventario.ConsultarExistenciaAsync(productoId, ct);
        return existencia is null
            ? Results.NotFound()
            : Results.Ok(new ExistenciaRespuesta(existencia.ProductoId, existencia.Stock));
    }

    private static async Task<IResult> ConsultarMovimientosAsync(
        int? productoId, int? pedidoId, IRepositorioInventario inventario, CancellationToken ct)
    {
        List<MovimientoInventario> movimientos = await inventario.ConsultarMovimientosAsync(productoId, pedidoId, ct);
        return Results.Ok(movimientos.ConvertAll(movimiento => new MovimientoRespuesta(
            movimiento.Id, movimiento.PedidoId, movimiento.ProductoId, movimiento.Tipo, movimiento.Cantidad, movimiento.Fecha)));
    }

    private static ProductoRespuesta CrearProductoRespuesta(Producto producto)
    {
        return new ProductoRespuesta(producto.Id, producto.Nombre, producto.Precio, producto.Stock);
    }

    private static PedidoRespuesta CrearPedidoRespuesta(Pedido pedido)
    {
        return new PedidoRespuesta(pedido.Id, pedido.Fecha, pedido.Estado, pedido.Detalles
            .OrderBy(detalle => detalle.ProductoId)
            .Select(detalle => new DetallePedidoRespuesta(detalle.ProductoId, detalle.Cantidad, detalle.PrecioUnitario))
            .ToList());
    }

    private static IResult ErrorValidacion(string campo, string mensaje)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]> { [campo] = [mensaje] });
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
