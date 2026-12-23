using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using PerishableCenter.Api.Inventario;
using PerishableCenter.Api.Persistencia;
using PerishableCenter.Api.Reportes;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
string connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Falta la cadena de conexión DefaultConnection.");

builder.Services.AddDbContext<InventarioDbContext>(options => options.UseSqlServer(connectionString));
builder.Services.AddScoped<ServicioPedidos>();
builder.Services.AddScoped<RepositorioReportePedidos>();
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter<EstadoPedido>(JsonNamingPolicy.CamelCase));
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter<TipoMovimiento>(JsonNamingPolicy.CamelCase));
});

WebApplication app = builder.Build();
app.MapGet("/", () => "Hello World!");
app.MapInventario();
app.MapReportes();

app.Run();

internal partial class Program { }
