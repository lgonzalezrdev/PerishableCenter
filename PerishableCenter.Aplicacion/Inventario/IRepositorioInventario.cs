using PerishableCenter.Dominio.Inventario;

namespace PerishableCenter.Aplicacion.Inventario;

public sealed record Existencia(int ProductoId, int Stock);

public interface IRepositorioInventario
{
    Task<List<Producto>> ConsultarProductosAsync(CancellationToken ct);
    Task<Producto?> ConsultarProductoAsync(int id, CancellationToken ct);
    Task RegistrarProductoAsync(Producto producto, CancellationToken ct);
    Task<bool> ActualizarProductoAsync(Producto producto, CancellationToken ct);
    Task<Existencia?> ConsultarExistenciaAsync(int productoId, CancellationToken ct);
    Task<List<MovimientoInventario>> ConsultarMovimientosAsync(int? productoId, int? pedidoId, CancellationToken ct);
}
