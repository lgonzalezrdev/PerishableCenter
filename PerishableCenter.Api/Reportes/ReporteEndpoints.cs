using PerishableCenter.Api.Persistencia;

namespace PerishableCenter.Api.Reportes;

internal static class ReporteEndpoints
{
    public static void MapReportes(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/reportes/pedidos", ConsultarPedidos);
    }

    private static IResult ConsultarPedidos(
        [AsParameters] ReportePedidosSolicitud solicitud, RepositorioReportePedidos repositorio, CancellationToken ct)
    {
        Dictionary<string, string[]> errores = [];
        if (solicitud.FechaFin < solicitud.FechaInicio)
        {
            errores["fechaFin"] = ["La fecha final debe ser igual o posterior a la fecha inicial."];
        }

        if (solicitud.NombreCliente?.Length > 150)
        {
            errores["nombreCliente"] = ["Indique un nombre de hasta 150 caracteres."];
        }

        return errores.Count > 0
            ? Results.ValidationProblem(errores)
            : Results.Ok(repositorio.ConsultarPedidosAsync(solicitud, ct));
    }
}
