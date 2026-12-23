using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PerishableCenter.Dominio.Inventario;

namespace PerishableCenter.Infraestructura.Persistencia;

internal sealed class InventarioDbContext(DbContextOptions<InventarioDbContext> options) : DbContext(options)
{
    public DbSet<Producto> Productos => Set<Producto>();
    public DbSet<Pedido> Pedidos => Set<Pedido>();
    public DbSet<DetallePedido> DetallesPedido => Set<DetallePedido>();
    public DbSet<MovimientoInventario> MovimientosInventario => Set<MovimientoInventario>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        EntityTypeBuilder<Producto> productos = modelBuilder.Entity<Producto>();
        productos.ToTable("Productos", tabla =>
        {
            tabla.HasCheckConstraint("CK_Productos_Stock", "[Stock] >= 0");
            tabla.HasCheckConstraint("CK_Productos_Precio", "[Precio] >= 0");
        });
        productos.Property(producto => producto.Nombre).HasMaxLength(150);
        productos.Property(producto => producto.Precio).HasPrecision(18, 2);
        productos.HasData(
            new Producto { Id = 1, Nombre = "Manzana", Precio = 1.25m, Stock = 10 },
            new Producto { Id = 2, Nombre = "Pera", Precio = 1.50m, Stock = 20 });

        EntityTypeBuilder<DetallePedido> detalles = modelBuilder.Entity<DetallePedido>();
        detalles.ToTable("DetallesPedido", tabla =>
            tabla.HasCheckConstraint("CK_DetallesPedido_Cantidad", "[Cantidad] > 0"));
        detalles.HasKey(detalle => new { detalle.PedidoId, detalle.ProductoId });
        detalles.Property(detalle => detalle.PrecioUnitario).HasPrecision(18, 2);
        detalles.HasOne<Producto>().WithMany()
            .HasForeignKey(detalle => detalle.ProductoId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Pedido>().HasMany(pedido => pedido.Detalles).WithOne()
            .HasForeignKey(detalle => detalle.PedidoId);

        EntityTypeBuilder<MovimientoInventario> movimientos = modelBuilder.Entity<MovimientoInventario>();
        movimientos.ToTable("MovimientosInventario", tabla =>
            tabla.HasCheckConstraint("CK_MovimientosInventario_Cantidad",
                "([Tipo] = 0 AND [Cantidad] < 0) OR ([Tipo] = 1 AND [Cantidad] > 0)"));
        movimientos.HasIndex(movimiento => new { movimiento.PedidoId, movimiento.ProductoId, movimiento.Tipo })
            .IsUnique();
        movimientos.HasIndex(movimiento => new { movimiento.ProductoId, movimiento.Id });
        movimientos.HasOne<DetallePedido>().WithMany()
            .HasForeignKey(movimiento => new { movimiento.PedidoId, movimiento.ProductoId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
