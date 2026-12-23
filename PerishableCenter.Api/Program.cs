using System.Text.Json;
using System.Text.Json.Serialization;
using PerishableCenter.Aplicacion.Inventario;
using PerishableCenter.Api.Inventario;
using PerishableCenter.Api.Reportes;
using PerishableCenter.Dominio.Inventario;
using PerishableCenter.Infraestructura;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.Services.AddOpenApi();
builder.Services.AgregarInfraestructura(builder.Configuration);
builder.Services.AddScoped<ServicioPedidos>();
builder.Services.AddScoped<ServicioProductos>();
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter<EstadoPedido>(JsonNamingPolicy.CamelCase));
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter<TipoMovimiento>(JsonNamingPolicy.CamelCase));
});

WebApplication app = builder.Build();
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(opciones =>
    {
        opciones.DocumentTitle = "Perishable Center — API";
        opciones.SwaggerEndpoint("/openapi/v1.json", "Perishable Center v1");
    });
}

app.MapGet("/", () => "Hello World!").ExcludeFromDescription();
app.MapInventario();
app.MapReportes();

app.Run();

internal partial class Program { }
