using System.Net;
using System.Net.Http.Json;

namespace PerishableCenter.Consola;

internal static class DemostracionInventario
{
    public static async Task EjecutarAsync(HttpClient http)
    {
        Console.Write("La demo crea un producto y dos pedidos de prueba. ¿Continuar? [s/N]: ");
        if (!string.Equals(Console.ReadLine()?.Trim(), "s", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        GuardarProductoSolicitud productoSolicitud = new($"Producto demo {DateTime.UtcNow:yyyyMMdd-HHmmss}", 1.75m, 10);
        ProductoRespuesta producto = await CrearAsync<GuardarProductoSolicitud, ProductoRespuesta>(
            http, "productos", productoSolicitud);
        Console.WriteLine($"Producto {producto.Id}: {producto.Nombre}. Stock inicial: {producto.Stock}.");

        RegistrarPedidoSolicitud pedidoSolicitud = new([new DetallePedidoSolicitud(producto.Id, 7)]);
        PedidoRespuesta primero = await CrearAsync<RegistrarPedidoSolicitud, PedidoRespuesta>(http, "pedidos", pedidoSolicitud);
        PedidoRespuesta segundo = await CrearAsync<RegistrarPedidoSolicitud, PedidoRespuesta>(http, "pedidos", pedidoSolicitud);
        Console.WriteLine($"Confirmando a la vez los pedidos {primero.Id} y {segundo.Id}, de 7 unidades cada uno…");

        HttpStatusCode[] resultados = await Task.WhenAll(
            ConfirmarAsync(http, primero.Id), ConfirmarAsync(http, segundo.Id));
        Console.WriteLine($"Pedido {primero.Id}: HTTP {(int)resultados[0]} {resultados[0]}");
        Console.WriteLine($"Pedido {segundo.Id}: HTTP {(int)resultados[1]} {resultados[1]}");
        if (!resultados.Contains(HttpStatusCode.NoContent) || !resultados.Contains(HttpStatusCode.Conflict))
        {
            Console.WriteLine("Resultado inesperado: se esperaba una confirmación (204) y un conflicto (409).");
            return;
        }

        int confirmado = resultados[0] == HttpStatusCode.NoContent ? primero.Id : segundo.Id;
        await MostrarStockAsync(http, producto.Id, "tras confirmar");

        using HttpResponseMessage cancelacion = await http.PostAsync($"pedidos/{confirmado}/cancelar", null);
        cancelacion.EnsureSuccessStatusCode();
        Console.WriteLine($"Pedido {confirmado} cancelado.");
        await MostrarStockAsync(http, producto.Id, "tras cancelar");

        MovimientoRespuesta[] movimientos = await http.GetFromJsonAsync<MovimientoRespuesta[]>(
            $"inventario/movimientos?pedidoId={confirmado}") ?? [];
        Console.WriteLine("Movimientos del pedido:");
        foreach (MovimientoRespuesta movimiento in movimientos)
        {
            Console.WriteLine($"  {movimiento.Tipo}: {movimiento.Cantidad} unidades");
        }
    }

    private static async Task<TRespuesta> CrearAsync<TSolicitud, TRespuesta>(
        HttpClient http, string ruta, TSolicitud solicitud) where TRespuesta : class
    {
        using HttpResponseMessage respuesta = await http.PostAsJsonAsync(ruta, solicitud);
        respuesta.EnsureSuccessStatusCode();
        return await respuesta.Content.ReadFromJsonAsync<TRespuesta>()
            ?? throw new InvalidDataException($"La API devolvió una respuesta vacía al crear en /{ruta}.");
    }

    private static async Task<HttpStatusCode> ConfirmarAsync(HttpClient http, int pedidoId)
    {
        using HttpResponseMessage respuesta = await http.PostAsync($"pedidos/{pedidoId}/confirmar", null);
        return respuesta.StatusCode;
    }

    private static async Task MostrarStockAsync(HttpClient http, int productoId, string momento)
    {
        ExistenciaRespuesta existencia = await http.GetFromJsonAsync<ExistenciaRespuesta>(
            $"inventario/existencias/{productoId}") ?? throw new InvalidDataException("La API no devolvió el stock.");
        Console.WriteLine($"Stock {momento}: {existencia.Stock}.");
    }

    private sealed record GuardarProductoSolicitud(string Nombre, decimal Precio, int Stock);
    private sealed record RegistrarPedidoSolicitud(DetallePedidoSolicitud[] Detalles);
    private sealed record DetallePedidoSolicitud(int ProductoId, int Cantidad);
    private sealed record PedidoRespuesta(int Id);
    private sealed record ExistenciaRespuesta(int Stock);
    private sealed record MovimientoRespuesta(string Tipo, int Cantidad);
}

internal sealed record ProductoRespuesta(int Id, string Nombre, decimal Precio, int Stock);
