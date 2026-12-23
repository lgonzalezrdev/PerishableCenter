USE [perishable_center_benchmark];
GO

-- Ajuste de compilacion: DISTINCT incluye las claves originales de orden
-- en una CTE y el SELECT externo las oculta. IdDetalle identifica la fila,
-- asi que agregar estas claves no cambia la deduplicacion.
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

    WITH Filas AS
    (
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
            FORMAT(p.FechaPedido, 'yyyy-MM') AS Periodo,
            p.FechaPedido AS FechaOrden,
            c.Nombre AS NombreOrden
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
    )
    SELECT IdPedido, FechaPedido, IdCliente, NombreCliente, IdDetalle, IdProducto,
           Producto, Categoria, Cantidad, PrecioUnitario, Total, Periodo
    FROM Filas
    ORDER BY FechaOrden DESC, NombreOrden ASC;
END;
GO
