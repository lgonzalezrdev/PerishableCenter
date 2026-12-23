USE [master];
GO

IF DB_ID(N'perishable_center_db') IS NULL
BEGIN
    CREATE DATABASE [perishable_center_db];
END;
GO
