using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using PerishableCenter.Consola;

Console.OutputEncoding = Encoding.UTF8;
const string direccionPredeterminada = "https://localhost:7161";
string direccion = args.Length == 0 ? direccionPredeterminada : args[0];
if (args.Length > 1 || !Uri.TryCreate(direccion, UriKind.Absolute, out Uri? url)
    || url.Scheme is not ("http" or "https") || url.Host.Length == 0
    || url.Query.Length > 0 || url.Fragment.Length > 0)
{
    Console.Error.WriteLine($"Uso: PerishableCenter.Consola [URL base de la API, por ejemplo {direccionPredeterminada}]");
    return 1;
}

using HttpClient http = new() { BaseAddress = new Uri(url.AbsoluteUri.TrimEnd('/') + "/") };
Console.WriteLine($"Perishable Center | API: {http.BaseAddress}");

while (true)
{
    Console.WriteLine("""

        1. Ver productos y existencias
        2. Demostrar la confirmación concurrente y la cancelación
        3. Consultar el reporte de pedidos 
        4. Aplicar las migraciones del inventario
        5. Poblar la base de datos del reporte
        0. Salir
        """);
    try
    {
        switch (Leer("Opción"))
        {
            case "1":
                await MostrarProductosAsync(http);
                break;
            case "2":
                await DemostracionInventario.EjecutarAsync(http);
                break;
            case "3":
                await MostrarReporteAsync(http);
                break;
            case "4":
                await PreparacionBasesDatos.AplicarMigracionesInventarioAsync();
                break;
            case "5":
                if (string.Equals(Leer("Se reemplazarán los datos de perishable_center_benchmark. ¿Continuar? [s/N]"),
                    "s", StringComparison.OrdinalIgnoreCase))
                {
                    await PreparacionBasesDatos.PoblarReporteAsync();
                }
                break;
            case "0":
            case null:
                return 0;
            default:
                Console.WriteLine("Elige una opción del menú.");
                break;
        }
    }
    catch (HttpRequestException error) when (error.StatusCode is null)
    {
        Console.Error.WriteLine($"No se pudo comunicar con {http.BaseAddress}: {error.Message}");
    }
    catch (Exception error) when (error is HttpRequestException or IOException or JsonException or InvalidDataException
        or SqlException or InvalidOperationException or ArgumentException)
    {
        Console.Error.WriteLine($"No se pudo completar la operación: {error.Message}");
    }
    catch (OperationCanceledException)
    {
        Console.Error.WriteLine("La API no respondió dentro del tiempo de espera.");
    }
}

static string? Leer(string mensaje)
{
    Console.Write($"{mensaje}: ");
    return Console.ReadLine()?.Trim();
}

static async Task MostrarProductosAsync(HttpClient http)
{
    ProductoRespuesta[] productos = await http.GetFromJsonAsync<ProductoRespuesta[]>("productos") ?? [];
    if (productos.Length == 0)
    {
        Console.WriteLine("No hay productos.");
        return;
    }

    Console.WriteLine($"{"ID",6}  {"Producto",-30}  {"Precio",12}  {"Stock",8}");
    foreach (ProductoRespuesta producto in productos)
    {
        Console.WriteLine($"{producto.Id,6}  {producto.Nombre,-30}  {producto.Precio,12:N2}  {producto.Stock,8}");
    }
}

static async Task MostrarReporteAsync(HttpClient http)
{
    const string inicioDatosSinteticos = "2024-01-01";
    const string finDatosSinteticos = "2025-12-31";
    const string formato = "yyyy-MM-dd";
    Console.WriteLine($"Los datos sintéticos del reporte abarcan del {inicioDatosSinteticos} al {finDatosSinteticos}.");
    string? inicio = Leer($"Fecha inicial AAAA-MM-DD [{inicioDatosSinteticos}]");
    string? fin = Leer($"Fecha final AAAA-MM-DD [{finDatosSinteticos}]");
    if (inicio is null || fin is null)
    {
        return;
    }

    if (!DateOnly.TryParseExact(inicio.Length == 0 ? inicioDatosSinteticos : inicio, formato,
            CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly fechaInicio)
        || !DateOnly.TryParseExact(fin.Length == 0 ? finDatosSinteticos : fin, formato,
            CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly fechaFin)
        || fechaInicio > fechaFin)
    {
        Console.WriteLine("Indica fechas válidas en formato AAAA-MM-DD y en orden.");
        return;
    }

    string? cliente = Leer("ID del cliente [vacío: todos; ejemplo: 1]");
    string? categoria = Leer("ID de la categoría [vacío: todas]");
    string? nombre = Leer("Nombre del cliente [vacío: sin filtro]");
    if (cliente is null || categoria is null || nombre is null)
    {
        return;
    }

    if ((cliente.Length > 0 && (!int.TryParse(cliente, out int idCliente) || idCliente < 1))
        || (categoria.Length > 0 && (!int.TryParse(categoria, out int idCategoria) || idCategoria < 1))
        || nombre.Length > 150)
    {
        Console.WriteLine("Usa identificadores enteros positivos y un nombre de hasta 150 caracteres.");
        return;
    }

    List<string> parametros =
    [
        FormattableString.Invariant($"fechaInicio={fechaInicio:yyyy-MM-dd}"),
        FormattableString.Invariant($"fechaFin={fechaFin:yyyy-MM-dd}")
    ];
    if (cliente.Length > 0)
    {
        parametros.Add($"idCliente={Uri.EscapeDataString(cliente)}");
    }

    if (categoria.Length > 0)
    {
        parametros.Add($"idCategoria={Uri.EscapeDataString(categoria)}");
    }

    if (nombre.Length > 0)
    {
        parametros.Add($"nombreCliente={Uri.EscapeDataString(nombre)}");
    }

    const int maximoFilas = 20;
    int mostradas = 0;
    await foreach (FilaReportePedidos? fila in http.GetFromJsonAsAsyncEnumerable<FilaReportePedidos>(
        $"reportes/pedidos?{string.Join("&", parametros)}"))
    {
        if (fila is null)
        {
            throw new InvalidDataException("La API devolvió un detalle de pedido vacío.");
        }

        if (mostradas == maximoFilas)
        {
            Console.WriteLine($"Se muestran los primeros {maximoFilas} detalles. Ajusta los filtros para acotar el reporte.");
            return;
        }

        if (mostradas == 0)
        {
            Console.WriteLine($"{"Pedido",7}  {"Fecha",-10}  {"Cliente",-22}  {"Producto",-24}  {"Cantidad",8}  {"Total",12}");
        }

        Console.WriteLine($"{fila.IdPedido,7}  {fila.FechaPedido,-10}  {fila.NombreCliente,-22}  "
            + $"{fila.Producto,-24}  {fila.Cantidad,8}  {fila.Total,12:N2}");
        mostradas++;
    }

    Console.WriteLine(mostradas == 0
        ? "No hay detalles para esas fechas y filtros. Para probar con los datos sintéticos, acepta las fechas por defecto y deja vacíos los filtros."
        : $"Detalles encontrados: {mostradas}");
}

internal sealed record FilaReportePedidos(
    int IdPedido, string FechaPedido, string NombreCliente, string Producto, int Cantidad, decimal Total);
