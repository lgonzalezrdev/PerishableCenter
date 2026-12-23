using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using PerishableCenter.Api.Inventario;
using PerishableCenter.Dominio.Inventario;
using Xunit;

namespace PerishableCenter.Api.Tests;

public sealed class InventarioTests(InventarioFixture fixture) : IClassFixture<InventarioFixture>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters =
        {
            new JsonStringEnumConverter<EstadoPedido>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
            new JsonStringEnumConverter<TipoMovimiento>(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
        }
    };

    [Fact]
    public async Task DosPedidosDeSieteUnidadesConStockDeDiezSoloConfirmanUno()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using HttpClient cliente = fixture.CrearCliente();
        ProductoRespuesta producto = await CrearProductoAsync(cliente, 10, ct);
        DetallePedidoSolicitud linea = new(producto.Id, 7);
        PedidoRespuesta primero = await CrearPedidoAsync(cliente, ct, linea);
        PedidoRespuesta segundo = await CrearPedidoAsync(cliente, ct, linea);

        Assert.Equal(10, (await ConsultarExistenciaAsync(cliente, producto.Id, ct)).Stock);
        Assert.Empty(await ConsultarMovimientosAsync(cliente, producto.Id, ct));

        HttpStatusCode[] resultados = await fixture.EjecutarEnConcurrenciaAsync(
            $"/pedidos/{primero.Id}/confirmar", $"/pedidos/{segundo.Id}/confirmar", ct);
        Assert.Equal(new[] { HttpStatusCode.NoContent, HttpStatusCode.Conflict }, resultados.Order());

        (PedidoRespuesta ganador, PedidoRespuesta perdedor) = resultados[0] == HttpStatusCode.NoContent
            ? (primero, segundo)
            : (segundo, primero);
        Assert.Equal(EstadoPedido.Confirmado, (await ConsultarPedidoAsync(cliente, ganador.Id, ct)).Estado);
        Assert.Equal(EstadoPedido.Pendiente, (await ConsultarPedidoAsync(cliente, perdedor.Id, ct)).Estado);
        Assert.Equal(3, (await ConsultarExistenciaAsync(cliente, producto.Id, ct)).Stock);
        MovimientoRespuesta salida = Assert.Single(await ConsultarMovimientosAsync(cliente, producto.Id, ct));
        VerificarMovimiento(salida, ganador.Id, producto.Id, TipoMovimiento.Salida, -7);

        using HttpResponseMessage cancelacion = await cliente.PostAsync($"/pedidos/{ganador.Id}/cancelar", null, ct);
        Assert.Equal(HttpStatusCode.NoContent, cancelacion.StatusCode);
        Assert.Equal(EstadoPedido.Cancelado, (await ConsultarPedidoAsync(cliente, ganador.Id, ct)).Estado);
        Assert.Equal(10, (await ConsultarExistenciaAsync(cliente, producto.Id, ct)).Stock);
        Assert.Collection(await ConsultarMovimientosAsync(cliente, producto.Id, ct),
            movimiento => Assert.Equal(salida, movimiento),
            movimiento => VerificarMovimiento(movimiento, ganador.Id, producto.Id, TipoMovimiento.Restitucion, 7));
    }

    [Fact]
    public async Task RepetirConfirmacionesYCancelacionesConcurrentesNoDuplicaMovimientos()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using HttpClient cliente = fixture.CrearCliente();
        ProductoRespuesta producto = await CrearProductoAsync(cliente, 10, ct);
        PedidoRespuesta pedido = await CrearPedidoAsync(cliente, ct, new DetallePedidoSolicitud(producto.Id, 7));
        string confirmar = $"/pedidos/{pedido.Id}/confirmar";
        string cancelar = $"/pedidos/{pedido.Id}/cancelar";

        Assert.All(await fixture.EjecutarEnConcurrenciaAsync(confirmar, confirmar, ct),
            codigo => Assert.Equal(HttpStatusCode.NoContent, codigo));
        Assert.Equal(EstadoPedido.Confirmado, (await ConsultarPedidoAsync(cliente, pedido.Id, ct)).Estado);
        Assert.Equal(3, (await ConsultarExistenciaAsync(cliente, producto.Id, ct)).Stock);
        VerificarMovimiento(Assert.Single(await ConsultarMovimientosAsync(cliente, producto.Id, ct)),
            pedido.Id, producto.Id, TipoMovimiento.Salida, -7);

        Assert.All(await fixture.EjecutarEnConcurrenciaAsync(cancelar, cancelar, ct),
            codigo => Assert.Equal(HttpStatusCode.NoContent, codigo));
        Assert.Equal(EstadoPedido.Cancelado, (await ConsultarPedidoAsync(cliente, pedido.Id, ct)).Estado);
        Assert.Equal(10, (await ConsultarExistenciaAsync(cliente, producto.Id, ct)).Stock);
        Assert.Collection(await ConsultarMovimientosAsync(cliente, producto.Id, ct),
            movimiento => VerificarMovimiento(movimiento, pedido.Id, producto.Id, TipoMovimiento.Salida, -7),
            movimiento => VerificarMovimiento(movimiento, pedido.Id, producto.Id, TipoMovimiento.Restitucion, 7));
    }

    [Fact]
    public async Task FaltaDeStockEnUnaLineaRevierteElPedidoYPermiteReintentar()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using HttpClient cliente = fixture.CrearCliente();
        ProductoRespuesta primero = await CrearProductoAsync(cliente, 10, ct);
        ProductoRespuesta segundo = await CrearProductoAsync(cliente, 0, ct);
        PedidoRespuesta pedido = await CrearPedidoAsync(cliente, ct,
            new DetallePedidoSolicitud(primero.Id, 7), new DetallePedidoSolicitud(segundo.Id, 1));
        string confirmar = $"/pedidos/{pedido.Id}/confirmar";

        using HttpResponseMessage rechazo = await cliente.PostAsync(confirmar, null, ct);
        Assert.Equal(HttpStatusCode.Conflict, rechazo.StatusCode);
        Assert.Equal(EstadoPedido.Pendiente, (await ConsultarPedidoAsync(cliente, pedido.Id, ct)).Estado);
        Assert.Equal(10, (await ConsultarExistenciaAsync(cliente, primero.Id, ct)).Stock);
        Assert.Equal(0, (await ConsultarExistenciaAsync(cliente, segundo.Id, ct)).Stock);
        string movimientos = $"/inventario/movimientos?pedidoId={pedido.Id}";
        Assert.Empty(await ConsultarAsync<MovimientoRespuesta[]>(cliente, movimientos, ct));

        using HttpResponseMessage reposicion = await cliente.PutAsJsonAsync($"/productos/{segundo.Id}",
            new GuardarProductoSolicitud("Reposición", 4m, 1), ct);
        Assert.Equal(HttpStatusCode.OK, reposicion.StatusCode);
        using HttpResponseMessage reintento = await cliente.PostAsync(confirmar, null, ct);
        Assert.Equal(HttpStatusCode.NoContent, reintento.StatusCode);
        PedidoRespuesta confirmado = await ConsultarPedidoAsync(cliente, pedido.Id, ct);
        Assert.Equal(EstadoPedido.Confirmado, confirmado.Estado);
        Assert.Equal(2, confirmado.Detalles.Count);
        Assert.Equal(segundo.Precio, Assert.Single(confirmado.Detalles, linea => linea.ProductoId == segundo.Id).PrecioUnitario);
        Assert.Equal(3, (await ConsultarExistenciaAsync(cliente, primero.Id, ct)).Stock);
        Assert.Equal(0, (await ConsultarExistenciaAsync(cliente, segundo.Id, ct)).Stock);
        MovimientoRespuesta[] salidas = await ConsultarAsync<MovimientoRespuesta[]>(cliente, movimientos, ct);
        Assert.Equal(2, salidas.Length);
        VerificarMovimiento(Assert.Single(salidas, salida => salida.ProductoId == primero.Id),
            pedido.Id, primero.Id, TipoMovimiento.Salida, -7);
        VerificarMovimiento(Assert.Single(salidas, salida => salida.ProductoId == segundo.Id),
            pedido.Id, segundo.Id, TipoMovimiento.Salida, -1);
    }

    [Fact]
    public async Task CancelarUnPedidoPendienteNoCambiaStockNiPermiteConfirmarlo()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using HttpClient cliente = fixture.CrearCliente();
        ProductoRespuesta producto = await CrearProductoAsync(cliente, 10, ct);
        PedidoRespuesta pedido = await CrearPedidoAsync(cliente, ct, new DetallePedidoSolicitud(producto.Id, 7));

        using HttpResponseMessage cancelacion = await cliente.PostAsync($"/pedidos/{pedido.Id}/cancelar", null, ct);
        Assert.Equal(HttpStatusCode.NoContent, cancelacion.StatusCode);
        using HttpResponseMessage confirmacion = await cliente.PostAsync($"/pedidos/{pedido.Id}/confirmar", null, ct);
        Assert.Equal(HttpStatusCode.Conflict, confirmacion.StatusCode);
        Assert.Equal(EstadoPedido.Cancelado, (await ConsultarPedidoAsync(cliente, pedido.Id, ct)).Estado);
        Assert.Equal(10, (await ConsultarExistenciaAsync(cliente, producto.Id, ct)).Stock);
        Assert.Empty(await ConsultarMovimientosAsync(cliente, producto.Id, ct));
    }

    [Fact]
    public async Task CatalogoIncluyeDatosInicialesYPermiteCrearConsultarYActualizar()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using HttpClient cliente = fixture.CrearCliente();
        ProductoRespuesta[] catalogo = await ConsultarAsync<ProductoRespuesta[]>(cliente, "/productos", ct);
        Assert.Contains(catalogo, producto => producto is { Id: 1, Nombre: "Manzana", Stock: 10 });
        Assert.Contains(catalogo, producto => producto is { Id: 2, Nombre: "Pera", Stock: 20 });

        ProductoRespuesta creado = await CrearProductoAsync(cliente, 5, ct);
        string ruta = $"/productos/{creado.Id}";
        Assert.Equal(creado, await ConsultarAsync<ProductoRespuesta>(cliente, ruta, ct));
        using HttpResponseMessage invalidacion = await cliente.PutAsJsonAsync(ruta,
            new GuardarProductoSolicitud("Producto actualizado", 3m, -1), ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalidacion.StatusCode);
        Assert.Equal(creado, await ConsultarAsync<ProductoRespuesta>(cliente, ruta, ct));

        using HttpResponseMessage actualizacion = await cliente.PutAsJsonAsync(ruta,
            new GuardarProductoSolicitud("Producto actualizado", 3m, 12), ct);
        Assert.Equal(HttpStatusCode.OK, actualizacion.StatusCode);
        Assert.Equal(new ProductoRespuesta(creado.Id, "Producto actualizado", 3m, 12),
            await ConsultarAsync<ProductoRespuesta>(cliente, ruta, ct));
    }

    [Theory]
    [InlineData("sinLineas")]
    [InlineData("sinCantidad")]
    [InlineData("duplicado")]
    [InlineData("productoInexistente")]
    public async Task RegistrarPedidoRechazaDetallesInvalidos(string caso)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using HttpClient cliente = fixture.CrearCliente();
        ProductoRespuesta producto = await CrearProductoAsync(cliente, 10, ct);
        DetallePedidoSolicitud linea = new(producto.Id, 7);
        DetallePedidoSolicitud[] detalles = caso switch
        {
            "sinLineas" => [],
            "sinCantidad" => [linea with { Cantidad = 0 }],
            "duplicado" => [linea, linea],
            "productoInexistente" => [linea with { ProductoId = int.MaxValue }],
            _ => throw new ArgumentOutOfRangeException(nameof(caso))
        };

        using HttpResponseMessage respuesta = await cliente.PostAsJsonAsync(
            "/pedidos", new RegistrarPedidoSolicitud(detalles), ct);
        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.Equal(10, (await ConsultarExistenciaAsync(cliente, producto.Id, ct)).Stock);
        Assert.Empty(await ConsultarMovimientosAsync(cliente, producto.Id, ct));
    }

    private static async Task<ProductoRespuesta> CrearProductoAsync(HttpClient cliente, int stock, CancellationToken ct)
    {
        using HttpResponseMessage respuesta = await cliente.PostAsJsonAsync(
            "/productos", new GuardarProductoSolicitud("Producto de prueba", 2.5m, stock), ct);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return Assert.IsType<ProductoRespuesta>(await respuesta.Content.ReadFromJsonAsync<ProductoRespuesta>(Json, ct));
    }

    private static async Task<PedidoRespuesta> CrearPedidoAsync(
        HttpClient cliente, CancellationToken ct, params DetallePedidoSolicitud[] detalles)
    {
        using HttpResponseMessage respuesta = await cliente.PostAsJsonAsync(
            "/pedidos", new RegistrarPedidoSolicitud(detalles), ct);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        PedidoRespuesta pedido = Assert.IsType<PedidoRespuesta>(await respuesta.Content.ReadFromJsonAsync<PedidoRespuesta>(Json, ct));
        Assert.Equal(EstadoPedido.Pendiente, pedido.Estado);
        return pedido;
    }

    private static Task<PedidoRespuesta> ConsultarPedidoAsync(HttpClient cliente, int id, CancellationToken ct)
        => ConsultarAsync<PedidoRespuesta>(cliente, $"/pedidos/{id}", ct);

    private static Task<ExistenciaRespuesta> ConsultarExistenciaAsync(HttpClient cliente, int productoId, CancellationToken ct)
        => ConsultarAsync<ExistenciaRespuesta>(cliente, $"/inventario/existencias/{productoId}", ct);

    private static Task<MovimientoRespuesta[]> ConsultarMovimientosAsync(HttpClient cliente, int productoId, CancellationToken ct)
        => ConsultarAsync<MovimientoRespuesta[]>(cliente, $"/inventario/movimientos?productoId={productoId}", ct);

    private static async Task<T> ConsultarAsync<T>(HttpClient cliente, string ruta, CancellationToken ct)
        => Assert.IsType<T>(await cliente.GetFromJsonAsync<T>(ruta, Json, ct));

    private static void VerificarMovimiento(
        MovimientoRespuesta movimiento, int pedidoId, int productoId, TipoMovimiento tipo, int cantidad)
    {
        Assert.Equal(pedidoId, movimiento.PedidoId);
        Assert.Equal(productoId, movimiento.ProductoId);
        Assert.Equal(tipo, movimiento.Tipo);
        Assert.Equal(cantidad, movimiento.Cantidad);
    }
}
