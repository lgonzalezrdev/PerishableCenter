USE [perishable_center_benchmark];
GO

CREATE OR ALTER PROCEDURE dbo.sp_ReportePedidosOptimizado
(
    @FechaInicio date,
    @FechaFin date,
    @IdCliente int = NULL,
    @IdCategoria int = NULL,
    @NombreCliente varchar(150) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    -- Ultimo instante del dia, incluso para la fecha maxima de datetime2.
    DECLARE @FinInclusivo datetime2(7) = DATETIME2FROMPARTS(
        YEAR(@FechaFin), MONTH(@FechaFin), DAY(@FechaFin), 23, 59, 59, 9999999, 7);
    -- FORMAT depende del calendario del idioma de sesion; conservarlo para otros idiomas.
    DECLARE @PeriodoIso bit = CASE WHEN @@LANGID IN (0, 5) THEN 1 ELSE 0 END; -- us_english, Espanol

    -- Las PK y FK aseguran una fila por IdDetalle: DISTINCT es redundante.
    SELECT
        p.IdPedido,
        CONVERT(varchar(10), p.FechaPedido, 103) AS FechaPedido,
        c.IdCliente,
        UPPER(c.Nombre) AS NombreCliente,
        dp.IdDetalle,
        pr.IdProducto,
        pr.Nombre AS Producto,
        ca.Nombre AS Categoria,
        dp.Cantidad,
        dp.PrecioUnitario,
        CAST(dp.Cantidad * dp.PrecioUnitario AS decimal(18,2)) AS Total,
        CASE WHEN @PeriodoIso = 1 THEN CONVERT(nvarchar(7), p.FechaPedido, 126)
             ELSE FORMAT(p.FechaPedido, 'yyyy-MM') END AS Periodo
    FROM dbo.Pedidos p
    JOIN dbo.Clientes c ON c.IdCliente = p.IdCliente
    JOIN dbo.DetallePedido dp ON dp.IdPedido = p.IdPedido
    JOIN dbo.Productos pr ON pr.IdProducto = dp.IdProducto
    JOIN dbo.Categorias ca ON ca.IdCategoria = pr.IdCategoria
    WHERE p.FechaPedido >= @FechaInicio
      AND p.FechaPedido <= @FinInclusivo
      AND (@IdCliente IS NULL OR p.IdCliente = @IdCliente)
      AND (@IdCategoria IS NULL OR pr.IdCategoria = @IdCategoria)
      -- La busqueda por subcadena (y sus comodines LIKE) conserva la semantica original.
      AND (@NombreCliente IS NULL OR UPPER(c.Nombre) LIKE '%' + UPPER(@NombreCliente) + '%')
    -- IdDetalle fija el orden de los empates sin cambiar las dos claves originales.
    ORDER BY p.FechaPedido DESC, c.Nombre ASC, dp.IdDetalle ASC
    -- Permite eliminar filtros opcionales nulos y estimar con los valores actuales.
    OPTION (RECOMPILE);
END;
GO
