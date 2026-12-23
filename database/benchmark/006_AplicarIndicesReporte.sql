USE [perishable_center_benchmark];
GO

-- Indices existentes antes de aplicar estos cambios: las cinco PK clustered
-- declaradas en 001. Ejecutar la medicion base antes de aplicar este script.
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Pedidos') AND name = N'IX_Pedidos_FechaPedido')
    CREATE INDEX IX_Pedidos_FechaPedido ON dbo.Pedidos (FechaPedido DESC) INCLUDE (IdCliente);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Pedidos') AND name = N'IX_Pedidos_IdCliente_FechaPedido')
    CREATE INDEX IX_Pedidos_IdCliente_FechaPedido ON dbo.Pedidos (IdCliente, FechaPedido DESC);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.DetallePedido') AND name = N'IX_DetallePedido_IdPedido')
    CREATE INDEX IX_DetallePedido_IdPedido ON dbo.DetallePedido (IdPedido) INCLUDE (IdProducto, Cantidad, PrecioUnitario);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Productos') AND name = N'IX_Productos_IdCategoria')
    CREATE INDEX IX_Productos_IdCategoria ON dbo.Productos (IdCategoria) INCLUDE (Nombre);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.DetallePedido') AND name = N'IX_DetallePedido_IdProducto')
    CREATE INDEX IX_DetallePedido_IdProducto ON dbo.DetallePedido (IdProducto) INCLUDE (IdPedido, Cantidad, PrecioUnitario);

COMMIT TRANSACTION;
GO
