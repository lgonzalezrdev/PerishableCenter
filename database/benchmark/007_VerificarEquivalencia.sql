-- Ejecutado por 008 con los mismos parametros para ambos procedimientos.
SET NOCOUNT ON;

CREATE TABLE #LineaBase
(
    IdPedido int NOT NULL,
    FechaPedido varchar(10) NOT NULL,
    IdCliente int NOT NULL,
    NombreCliente varchar(150) NOT NULL,
    IdDetalle int NOT NULL PRIMARY KEY,
    IdProducto int NOT NULL,
    Producto varchar(150) NOT NULL,
    Categoria varchar(150) NOT NULL,
    Cantidad int NOT NULL,
    PrecioUnitario decimal(18,2) NOT NULL,
    Total decimal(18,2) NOT NULL,
    Periodo nvarchar(4000) NOT NULL
);

SELECT TOP (0) * INTO #Optimizado FROM #LineaBase;
ALTER TABLE #Optimizado ADD PRIMARY KEY (IdDetalle);

INSERT #LineaBase
EXEC dbo.sp_ReportePedidos @FechaInicio, @FechaFin, @IdCliente, @IdCategoria, @NombreCliente;

INSERT #Optimizado
EXEC dbo.sp_ReportePedidosOptimizado @FechaInicio, @FechaFin, @IdCliente, @IdCategoria, @NombreCliente;

DECLARE @Filas bigint = (SELECT COUNT_BIG(*) FROM #LineaBase);

-- Las PK detectan duplicados. Mismo conteo y coincidencia de cada fila base
-- implican igualdad en ambos sentidos. Comparar el texto por bytes preserva
-- diferencias de mayusculas y acentos que la intercalacion podria ocultar.
IF @Filas <> (SELECT COUNT_BIG(*) FROM #Optimizado)
    OR EXISTS
    (
        SELECT 1
        FROM #LineaBase AS b
        LEFT JOIN #Optimizado AS o ON o.IdDetalle = b.IdDetalle
        WHERE o.IdDetalle IS NULL OR EXISTS
        (
            SELECT b.IdPedido, CONVERT(varbinary(10), b.FechaPedido), b.IdCliente,
                   CONVERT(varbinary(150), b.NombreCliente), b.IdProducto,
                   CONVERT(varbinary(150), b.Producto), CONVERT(varbinary(150), b.Categoria),
                   b.Cantidad, b.PrecioUnitario, b.Total, CONVERT(varbinary(8000), b.Periodo)
            EXCEPT
            SELECT o.IdPedido, CONVERT(varbinary(10), o.FechaPedido), o.IdCliente,
                   CONVERT(varbinary(150), o.NombreCliente), o.IdProducto,
                   CONVERT(varbinary(150), o.Producto), CONVERT(varbinary(150), o.Categoria),
                   o.Cantidad, o.PrecioUnitario, o.Total, CONVERT(varbinary(8000), o.Periodo)
        )
    )
    THROW 50001, 'Los resultados de ambos procedimientos son distintos.', 1;

SELECT @Filas;
