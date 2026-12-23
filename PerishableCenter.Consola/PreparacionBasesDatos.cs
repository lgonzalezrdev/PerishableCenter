using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PerishableCenter.Infraestructura;

namespace PerishableCenter.Consola;

internal static class PreparacionBasesDatos
{
    internal static async Task AplicarMigracionesInventarioAsync()
    {
        using ConfigurationManager configuracion = LeerConfiguracion();
        ServiceCollection servicios = new();
        servicios.AgregarInfraestructura(configuracion);
        await using ServiceProvider proveedor = servicios.BuildServiceProvider();
        await proveedor.AplicarMigracionesInventarioAsync();
        Console.WriteLine("La base del inventario está al día con las migraciones.");
    }

    internal static async Task PoblarReporteAsync()
    {
        using ConfigurationManager configuracion = LeerConfiguracion();
        string cadena = configuracion.GetConnectionString("ReportePedidos")
            ?? throw new InvalidOperationException("Falta la cadena de conexión ReportePedidos.");
        SqlConnectionStringBuilder conexion = new(cadena);
        if (conexion.DataSource.Length == 0 || !conexion.IntegratedSecurity
            || !string.Equals(conexion.InitialCatalog, "perishable_center_benchmark", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "La carga del reporte requiere una instancia, autenticación integrada y la base perishable_center_benchmark.");
        }

        string[] scripts =
        [
            "001_CrearBaseBenchmark.sql",
            "002_GenerarDatosReferencia.sql",
            "004_ReportePedidosLineaBase.sql",
            "005_ReportePedidosOptimizado.sql",
            "006_AplicarIndicesReporte.sql"
        ];
        foreach (string script in scripts)
        {
            Console.WriteLine($"Ejecutando {script} en {conexion.DataSource}...");
            await EjecutarScriptAsync(conexion, script);
        }

        Console.WriteLine("La base del reporte está lista.");
    }

    private static ConfigurationManager LeerConfiguracion()
    {
        ConfigurationManager configuracion = new();
        configuracion.SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json")
            .AddEnvironmentVariables();
        return configuracion;
    }

    private static async Task EjecutarScriptAsync(SqlConnectionStringBuilder conexion, string script)
    {
        string ruta = Path.Combine(AppContext.BaseDirectory, "benchmark", script);
        ProcessStartInfo inicio = new("sqlcmd") { UseShellExecute = false };
        foreach (string argumento in new[] { "-S", conexion.DataSource, "-E", "-b", "-i", ruta })
        {
            inicio.ArgumentList.Add(argumento);
        }
        if (conexion.TrustServerCertificate)
        {
            inicio.ArgumentList.Add("-C");
        }

        using Process proceso = new() { StartInfo = inicio };
        try
        {
            proceso.Start();
        }
        catch (Win32Exception error)
        {
            throw new InvalidOperationException("No se pudo iniciar sqlcmd. Verifica que esté disponible en PATH.", error);
        }

        await proceso.WaitForExitAsync();
        if (proceso.ExitCode != 0)
        {
            throw new InvalidOperationException($"Falló {script} (sqlcmd: {proceso.ExitCode}).");
        }
    }
}
