using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PerishableCenter.Infraestructura.Persistencia;
using Xunit;

namespace PerishableCenter.Api.Tests;

public sealed class InventarioFixture : IAsyncLifetime
{
    private readonly InterceptorConcurrencia interceptor = new();
    private readonly WebApplicationFactory<Program> aplicacion;
    private readonly string nombreBase = $"perishable_inventario_pruebas_{Guid.NewGuid():N}";

    public InventarioFixture()
    {
        const string localDb = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=true";
        SqlConnectionStringBuilder conexion = new(Environment.GetEnvironmentVariable("PERISHABLE_TEST_SQLSERVER") ?? localDb)
        {
            InitialCatalog = nombreBase,
            AttachDBFilename = string.Empty
        };
        aplicacion = new AplicacionInventario(conexion.ConnectionString, interceptor);
    }

    public HttpClient CrearCliente() => aplicacion.CreateClient();

    public async ValueTask InitializeAsync()
    {
        await using AsyncServiceScope scope = aplicacion.Services.CreateAsyncScope();
        InventarioDbContext db = ObtenerContextoDePrueba(scope.ServiceProvider);
        await db.Database.MigrateAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await using AsyncServiceScope scope = aplicacion.Services.CreateAsyncScope();
            InventarioDbContext db = ObtenerContextoDePrueba(scope.ServiceProvider);
            await db.Database.EnsureDeletedAsync();
        }
        finally
        {
            await aplicacion.DisposeAsync();
        }
    }

    private InventarioDbContext ObtenerContextoDePrueba(IServiceProvider servicios)
    {
        InventarioDbContext db = servicios.GetRequiredService<InventarioDbContext>();
        Assert.Equal(nombreBase, db.Database.GetDbConnection().Database);
        return db;
    }

    public async Task<HttpStatusCode[]> EjecutarEnConcurrenciaAsync(
        string primeraRuta, string segundaRuta, CancellationToken ct)
    {
        using HttpClient primerCliente = CrearCliente();
        using HttpClient segundoCliente = CrearCliente();
        BarreraTransacciones barrera = new();
        interceptor.Activar(barrera);
        try
        {
            Task<HttpResponseMessage> primeraTarea = primerCliente.PostAsync(primeraRuta, null, ct);
            Task<HttpResponseMessage> segundaTarea = segundoCliente.PostAsync(segundaRuta, null, ct);
            HttpResponseMessage[] respuestas = await Task.WhenAll(primeraTarea, segundaTarea);
            using HttpResponseMessage primera = respuestas[0];
            using HttpResponseMessage segunda = respuestas[1];

            Assert.Equal(2, barrera.Sesiones.Distinct().Count());
            return [primera.StatusCode, segunda.StatusCode];
        }
        finally
        {
            interceptor.Activar(null);
        }
    }

    private sealed class AplicacionInventario(string conexion, InterceptorConcurrencia interceptor)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureLogging(logging =>
                logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Warning));
            builder.ConfigureTestServices(services => services.ConfigureDbContext<InventarioDbContext>(
                options => options.UseSqlServer(conexion).AddInterceptors(interceptor)));
        }
    }

    private sealed class InterceptorConcurrencia : DbTransactionInterceptor
    {
        private BarreraTransacciones? barrera;

        public void Activar(BarreraTransacciones? nuevaBarrera) => Volatile.Write(ref barrera, nuevaBarrera);

        public override async ValueTask<DbTransaction> TransactionStartedAsync(
            DbConnection connection, TransactionEndEventData eventData, DbTransaction result, CancellationToken ct)
        {
            BarreraTransacciones? activa = Volatile.Read(ref barrera);
            if (activa is not null)
            {
                await activa.EsperarAmbasAsync(((SqlConnection)connection).ServerProcessId, ct);
            }

            return result;
        }
    }

    private sealed class BarreraTransacciones
    {
        private readonly TaskCompletionSource ambasAbiertas = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ConcurrentQueue<int> Sesiones { get; } = new();

        public Task EsperarAmbasAsync(int sesion, CancellationToken ct)
        {
            // Cada solicitud retiene su propia transacción abierta hasta que la otra también la inicia.
            Sesiones.Enqueue(sesion);
            if (Sesiones.Count == 2)
            {
                ambasAbiertas.TrySetResult();
            }

            return ambasAbiertas.Task.WaitAsync(TimeSpan.FromSeconds(15), ct);
        }
    }
}
