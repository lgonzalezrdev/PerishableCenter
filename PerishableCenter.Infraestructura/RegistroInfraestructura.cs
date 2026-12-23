using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PerishableCenter.Aplicacion.Inventario;
using PerishableCenter.Aplicacion.Reportes;
using PerishableCenter.Infraestructura.Persistencia;

namespace PerishableCenter.Infraestructura;

public static class RegistroInfraestructura
{
    public static async Task AplicarMigracionesInventarioAsync(this IServiceProvider servicios)
    {
        await using AsyncServiceScope alcance = servicios.CreateAsyncScope();
        InventarioDbContext contexto = alcance.ServiceProvider.GetRequiredService<InventarioDbContext>();
        await contexto.Database.MigrateAsync();
    }

    public static void AgregarInfraestructura(this IServiceCollection servicios, IConfiguration configuracion)
    {
        string cadenaInventario = configuracion.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Falta la cadena de conexión DefaultConnection.");

        servicios.AddDbContext<InventarioDbContext>(opciones => opciones.UseSqlServer(cadenaInventario));
        servicios.AddScoped<IRepositorioInventario, RepositorioInventario>();
        servicios.AddScoped<IRepositorioPedidos, RepositorioPedidos>();
        servicios.AddScoped<IRepositorioReportePedidos>(proveedor =>
        {
            string cadenaReporte = proveedor.GetRequiredService<IConfiguration>().GetConnectionString("ReportePedidos")
                ?? throw new InvalidOperationException("Falta la cadena de conexión ReportePedidos.");
            return new RepositorioReportePedidos(cadenaReporte);
        });
    }
}
