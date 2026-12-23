using Microsoft.EntityFrameworkCore;
using PerishableCenter.Aplicacion.Inventario;
using PerishableCenter.Dominio.Inventario;

namespace PerishableCenter.Infraestructura.Persistencia;

internal sealed class RepositorioInventario(InventarioDbContext db) : IRepositorioInventario
{
    public Task<List<Producto>> ConsultarProductosAsync(CancellationToken ct)
    {
        return db.Productos.AsNoTracking().OrderBy(producto => producto.Id).ToListAsync(ct);
    }

    public Task<Producto?> ConsultarProductoAsync(int id, CancellationToken ct)
    {
        return db.Productos.AsNoTracking().SingleOrDefaultAsync(producto => producto.Id == id, ct);
    }

    public async Task RegistrarProductoAsync(Producto producto, CancellationToken ct)
    {
        db.Productos.Add(producto);
        await db.SaveChangesAsync(ct);
    }

    public async Task<bool> ActualizarProductoAsync(Producto producto, CancellationToken ct)
    {
        int filas = await db.Productos.Where(actual => actual.Id == producto.Id).ExecuteUpdateAsync(
            cambios => cambios.SetProperty(actual => actual.Nombre, producto.Nombre)
                .SetProperty(actual => actual.Precio, producto.Precio)
                .SetProperty(actual => actual.Stock, producto.Stock), ct);
        return filas == 1;
    }

    public Task<Existencia?> ConsultarExistenciaAsync(int productoId, CancellationToken ct)
    {
        return db.Productos.Where(producto => producto.Id == productoId)
            .Select(producto => new Existencia(producto.Id, producto.Stock))
            .SingleOrDefaultAsync(ct);
    }

    public Task<List<MovimientoInventario>> ConsultarMovimientosAsync(int? productoId, int? pedidoId, CancellationToken ct)
    {
        IQueryable<MovimientoInventario> consulta = db.MovimientosInventario.AsNoTracking();
        if (productoId.HasValue)
        {
            consulta = consulta.Where(movimiento => movimiento.ProductoId == productoId);
        }

        if (pedidoId.HasValue)
        {
            consulta = consulta.Where(movimiento => movimiento.PedidoId == pedidoId);
        }

        return consulta.OrderBy(movimiento => movimiento.Id).ToListAsync(ct);
    }
}
