USE [perishable_center_benchmark];
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

-- Reconstruye exclusivamente los datos sinteticos del benchmark.
DELETE FROM dbo.DetallePedido;
DELETE FROM dbo.Pedidos;
DELETE FROM dbo.Productos;
DELETE FROM dbo.Categorias;
DELETE FROM dbo.Clientes;

CREATE TABLE #Numeros (Numero int NOT NULL PRIMARY KEY);

WITH Digitos AS
(
    SELECT Digito FROM (VALUES (0),(1),(2),(3),(4),(5),(6),(7),(8),(9)) AS Valores(Digito)
)
INSERT #Numeros (Numero)
SELECT 1 + a.Digito + 10 * b.Digito + 100 * c.Digito
         + 1000 * d.Digito + 10000 * e.Digito + 100000 * f.Digito
FROM Digitos a
CROSS JOIN Digitos b
CROSS JOIN Digitos c
CROSS JOIN Digitos d
CROSS JOIN Digitos e
CROSS JOIN Digitos f;

INSERT dbo.Clientes (IdCliente, Nombre)
SELECT Numero, CONCAT('Cliente ', RIGHT(CONCAT('00000', Numero), 5))
FROM #Numeros WHERE Numero <= 20000;

INSERT dbo.Categorias (IdCategoria, Nombre)
SELECT Numero, CONCAT('Categoria ', Numero)
FROM #Numeros WHERE Numero <= 500;

INSERT dbo.Productos (IdProducto, IdCategoria, Nombre)
SELECT Numero, 1 + (Numero - 1) % 500, CONCAT('Producto ', Numero)
FROM #Numeros WHERE Numero <= 50000;

INSERT dbo.Pedidos (IdPedido, IdCliente, FechaPedido)
SELECT Numero, 1 + ((Numero - 1) * 73) % 20000,
       CASE Numero
           WHEN 1 THEN CONVERT(datetime2(7), '2024-01-01T00:00:00')
           WHEN 2 THEN CONVERT(datetime2(7), '2024-01-01T23:59:59.9999999')
           WHEN 3 THEN CONVERT(datetime2(7), '2024-01-02T00:00:00')
           ELSE DATEADD(SECOND, (Numero * 6121) % 86400,
                        DATEADD(DAY, (Numero * 109) % 731, CONVERT(datetime2(7), '2024-01-01')))
       END
FROM #Numeros WHERE Numero <= 200000;

INSERT dbo.DetallePedido (IdDetalle, IdPedido, IdProducto, Cantidad, PrecioUnitario)
SELECT Numero, 1 + (Numero - 1) / 5,
       1 + ((Numero - 1) * CONVERT(bigint, 15401)) % 50000,
       1 + (Numero / 13) % 30,
       (100 + (Numero * 17) % 25000) / 100.0
FROM #Numeros;

DROP TABLE #Numeros;
COMMIT TRANSACTION;

SELECT 'Clientes' AS Tabla, COUNT_BIG(*) AS Filas FROM dbo.Clientes
UNION ALL SELECT 'Categorias', COUNT_BIG(*) FROM dbo.Categorias
UNION ALL SELECT 'Productos', COUNT_BIG(*) FROM dbo.Productos
UNION ALL SELECT 'Pedidos', COUNT_BIG(*) FROM dbo.Pedidos
UNION ALL SELECT 'DetallePedido', COUNT_BIG(*) FROM dbo.DetallePedido;
GO
