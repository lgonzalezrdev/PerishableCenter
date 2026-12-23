-- Referencia literal. La instalacion ejecuta 004 en su lugar: SQL Server
-- no admite ordenar un SELECT DISTINCT por columnas fuera de su proyeccion.
CREATE OR ALTER PROCEDURE dbo.sp_ReportePedidos
(
    @FechaInicio DATE,
    @FechaFin DATE,
    @IdCliente INT = NULL,
    @IdCategoria INT = NULL,
    @NombreCliente VARCHAR(150) = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT DISTINCT
        p.IdPedido,
        CONVERT(VARCHAR(10), p.FechaPedido, 103) AS FechaPedido,
        c.IdCliente,
        UPPER(c.Nombre) AS NombreCliente,
        dp.IdDetalle,
        pr.IdProducto,
        pr.Nombre AS Producto,
        ca.Nombre AS Categoria,
        dp.Cantidad,
        dp.PrecioUnitario,
        CAST(dp.Cantidad * dp.PrecioUnitario AS DECIMAL(18,2)) AS Total,
        FORMAT(p.FechaPedido, 'yyyy-MM') AS Periodo
    FROM dbo.Pedidos p
    INNER JOIN dbo.Clientes c
        ON c.IdCliente = p.IdCliente
    INNER JOIN dbo.DetallePedido dp
        ON dp.IdPedido = p.IdPedido
    INNER JOIN dbo.Productos pr
        ON pr.IdProducto = dp.IdProducto
    INNER JOIN dbo.Categorias ca
        ON ca.IdCategoria = pr.IdCategoria
    WHERE
        CONVERT(DATE, p.FechaPedido) BETWEEN @FechaInicio AND @FechaFin
        AND ISNULL(@IdCliente, c.IdCliente) = c.IdCliente
        AND ISNULL(@IdCategoria, ca.IdCategoria) = ca.IdCategoria
        AND (
            @NombreCliente IS NULL
            OR UPPER(c.Nombre) LIKE '%' + UPPER(@NombreCliente) + '%'
        )
    ORDER BY
        p.FechaPedido DESC,
        c.Nombre ASC;
END;
GO
