USE [master];
GO

IF DB_ID(N'perishable_center_benchmark') IS NULL
BEGIN
    CREATE DATABASE [perishable_center_benchmark];
    ALTER DATABASE [perishable_center_benchmark] SET RECOVERY SIMPLE;
END;
GO

USE [perishable_center_benchmark];
GO

SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF OBJECT_ID(N'dbo.Clientes', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Clientes
    (
        IdCliente int NOT NULL CONSTRAINT PK_Clientes PRIMARY KEY,
        Nombre varchar(150) NOT NULL
    );
END;

IF OBJECT_ID(N'dbo.Categorias', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Categorias
    (
        IdCategoria int NOT NULL CONSTRAINT PK_Categorias PRIMARY KEY,
        Nombre varchar(150) NOT NULL
    );
END;

IF OBJECT_ID(N'dbo.Productos', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Productos
    (
        IdProducto int NOT NULL CONSTRAINT PK_Productos PRIMARY KEY,
        IdCategoria int NOT NULL CONSTRAINT FK_Productos_Categorias REFERENCES dbo.Categorias (IdCategoria),
        Nombre varchar(150) NOT NULL
    );
END;

IF OBJECT_ID(N'dbo.Pedidos', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Pedidos
    (
        IdPedido int NOT NULL CONSTRAINT PK_Pedidos PRIMARY KEY,
        IdCliente int NOT NULL CONSTRAINT FK_Pedidos_Clientes REFERENCES dbo.Clientes (IdCliente),
        FechaPedido datetime2(7) NOT NULL
    );
END;

IF OBJECT_ID(N'dbo.DetallePedido', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.DetallePedido
    (
        IdDetalle int NOT NULL CONSTRAINT PK_DetallePedido PRIMARY KEY,
        IdPedido int NOT NULL CONSTRAINT FK_DetallePedido_Pedidos REFERENCES dbo.Pedidos (IdPedido),
        IdProducto int NOT NULL CONSTRAINT FK_DetallePedido_Productos REFERENCES dbo.Productos (IdProducto),
        Cantidad int NOT NULL,
        PrecioUnitario decimal(18,2) NOT NULL
    );
END;

COMMIT TRANSACTION;
GO
