using PerishableCenter.Dominio.Inventario;

namespace PerishableCenter.Aplicacion.Inventario;

public sealed record ErrorProducto(string Campo, string Mensaje);

public sealed record ResultadoGuardarProducto(Producto? Producto, ErrorProducto? Error);

public sealed class ServicioProductos(IRepositorioInventario inventario)
{
    public async Task<ResultadoGuardarProducto> GuardarProductoAsync(
        int? id, string? nombre, decimal? precio, int? stock, CancellationToken ct)
    {
        nombre = nombre?.Trim();
        if (string.IsNullOrEmpty(nombre) || nombre.Length > 150)
        {
            return new(null, new("nombre", "Indique un nombre de hasta 150 caracteres."));
        }

        if (precio is null or < 0 or > 9_999_999_999_999_999.99m || decimal.Round(precio.Value, 2) != precio.Value)
        {
            return new(null, new("precio", "Indique un precio no negativo, con hasta 16 dígitos enteros y 2 decimales."));
        }

        if (stock is null or < 0)
        {
            return new(null, new("stock", "Indique un stock entero no negativo."));
        }

        Producto producto = new() { Id = id.GetValueOrDefault(), Nombre = nombre, Precio = precio.Value, Stock = stock.Value };
        if (id is null)
        {
            await inventario.RegistrarProductoAsync(producto, ct);
            return new(producto, null);
        }

        bool actualizado = await inventario.ActualizarProductoAsync(producto, ct);
        return new(actualizado ? producto : null, null);
    }
}
