using PerishableCenter.Aplicacion.Reportes;

namespace PerishableCenter.Api.Reportes;

internal static class ReporteEndpoints
{
    public static void MapReportes(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/reportes/pedidos", ConsultarPedidos)
            .WithTags("Reportes")
            .Produces<FilaReportePedidos[]>()
            .ProducesValidationProblem();
    }

    private static IResult ConsultarPedidos(
        [AsParameters] ReportePedidosSolicitud solicitud, IRepositorioReportePedidos repositorio, CancellationToken ct)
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

        if (errores.Count > 0)
        {
            return Results.ValidationProblem(errores);
        }

        FiltroReportePedidos filtro = new(
            solicitud.FechaInicio, solicitud.FechaFin, solicitud.IdCliente, solicitud.IdCategoria, solicitud.NombreCliente);
        return Results.Ok(repositorio.ConsultarPedidosAsync(filtro, ct));
    }
}
