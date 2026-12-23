# Perishable Center

API de pedidos e inventario y ejercicio de optimización de un reporte en SQL Server. La solución usa ASP.NET Core Minimal API y EF Core, con proyectos separados para Dominio, Aplicación, Infraestructura y API. Incluye Swagger UI y un cliente de consola para probar ambos ejercicios.

## Requisitos

- Windows con Windows PowerShell y el SDK de .NET 10 o posterior. La aplicación y las pruebas requieren el runtime de ASP.NET Core 10.
- SQL Server 2025 Express LocalDB, instancia `MSSQLLocalDB`, y `sqlcmd` disponible en `PATH`. Los comandos usan autenticación integrada; el usuario debe poder crear bases de datos.
- Herramienta `dotnet-ef` 10.0.16, la misma versión de EF Core que usa la solución.

Ejecuta los comandos desde la raíz del repositorio. Las conexiones por defecto están en [`PerishableCenter.Api/appsettings.json`](PerishableCenter.Api/appsettings.json). Para usar otra instancia, ajusta el servidor de los comandos y las variables `ConnectionStrings__DefaultConnection` y `ConnectionStrings__ReportePedidos`.

## 1. Inventario

```powershell
dotnet build .\PerishableCenter.sln
dotnet tool install --global dotnet-ef --version 10.0.16

$servidor = '(localdb)\MSSQLLocalDB'
SqlLocalDB start MSSQLLocalDB
sqlcmd -S $servidor -E -C -b -i .\database\001_CrearBaseLocal.sql
dotnet ef database update --project .\PerishableCenter.Infraestructura --startup-project .\PerishableCenter.Api

dotnet run --project .\PerishableCenter.Api --launch-profile http -- --urls http://localhost:5080
```

Instala `dotnet-ef` solo si aún no tienes la versión indicada. La migración crea el esquema de `perishable_center_db` y carga Manzana (10 unidades) y Pera (20 unidades). La API se puede iniciar con esta base; la base del reporte se prepara por separado.

### Probar desde Swagger UI o la consola

- **Swagger UI:** abre [`http://localhost:5080/swagger`](http://localhost:5080/swagger), elige un endpoint y usa **Try it out** → **Execute**. El perfil `http` habilita el entorno `Development`, donde está disponible Swagger.
- **Consola:** con la API en ejecución, abre otra terminal en la raíz del repositorio y ejecuta:

  ```powershell
  dotnet run --project .\PerishableCenter.Consola
  ```

  El menú muestra productos y stock, ejecuta la demostración de inventario y permite consultar el reporte. La demo crea un producto con 10 unidades y dos pedidos de 7; muestra cuál se confirma, el stock tras confirmar (`3`), el stock tras cancelar (`10`) y los movimientos registrados. Cada ejecución deja sus registros de demostración en la base.

  Si usas otro puerto, pasa la URL al cliente: `dotnet run --project .\PerishableCenter.Consola -- http://localhost:5264`.

| Método y ruta | Operación |
| --- | --- |
| `GET /productos`, `GET /productos/{id}` | Listar o consultar productos. |
| `POST /productos`, `PUT /productos/{id}` | Crear o actualizar con `nombre`, `precio` y `stock`. |
| `POST /pedidos`, `GET /pedidos/{id}` | Crear o consultar un pedido. |
| `POST /pedidos/{id}/confirmar` | Confirmar y descontar existencias. |
| `POST /pedidos/{id}/cancelar` | Cancelar; si estaba confirmado, restituir existencias. |
| `GET /inventario/existencias/{productoId}` | Consultar el stock actual. |
| `GET /inventario/movimientos` | Consultar salidas y restituciones; admite `productoId` y `pedidoId` como filtros. |

Desde otra terminal, este ejemplo crea un producto con 10 unidades, confirma un pedido de 7 y después lo cancela:

```powershell
$api = 'http://localhost:5080'
$producto = Invoke-RestMethod -Method Post "$api/productos" -ContentType 'application/json' `
    -Body '{"nombre":"Naranja","precio":1.75,"stock":10}'
$pedido = Invoke-RestMethod -Method Post "$api/pedidos" -ContentType 'application/json' `
    -Body (@{ detalles = @(@{ productoId = $producto.id; cantidad = 7 }) } | ConvertTo-Json -Depth 4)

Invoke-RestMethod -Method Post "$api/pedidos/$($pedido.id)/confirmar"
Invoke-RestMethod "$api/inventario/existencias/$($producto.id)" # stock: 3
Invoke-RestMethod -Method Post "$api/pedidos/$($pedido.id)/cancelar"
Invoke-RestMethod "$api/inventario/existencias/$($producto.id)" # stock: 10
Invoke-RestMethod "$api/inventario/movimientos?pedidoId=$($pedido.id)"
```

Confirmar o cancelar actualiza estado, stock y movimientos en una misma transacción. Repetir una confirmación o cancelación ya aplicada devuelve `204` sin duplicar sus efectos. El stock insuficiente devuelve `409` y deja el pedido pendiente.

### Verificar la concurrencia

```powershell
dotnet test --solution .\PerishableCenter.sln

# Con la API escuchando en el puerto 5080:
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\VerificarInventario.ps1
```

Las pruebas de integración crean y eliminan una base temporal. Pueden usar otra instancia mediante `PERISHABLE_TEST_SQLSERVER` (cadena de conexión). El script HTTP crea sus propios productos y pedidos en la base de la API. En la carrera entre dos pedidos de 7 con stock de 10 se espera un `204` y un `409`, una sola salida de 7 y stock de 3. Al cancelar el pedido confirmado se espera una sola restitución y stock de 10.

## 2. Reporte de pedidos

### Preparar la base para la API

Desde una terminal de PowerShell, ejecuta los scripts siguientes en orden. `002` reconstruye los datos sintéticos de `perishable_center_benchmark`: 20 000 clientes, 500 categorías, 50 000 productos, 200 000 pedidos y 1 000 000 de detalles.

```powershell
$servidor = '(localdb)\MSSQLLocalDB'
$scripts = @(
    '001_CrearBaseBenchmark.sql'
    '002_GenerarDatosReferencia.sql'
    '004_ReportePedidosLineaBase.sql'
    '005_ReportePedidosOptimizado.sql'
    '006_AplicarIndicesReporte.sql'
)
foreach ($script in $scripts) {
    sqlcmd -S $servidor -E -C -b -i ".\database\benchmark\$script"
    if ($LASTEXITCODE -ne 0) { throw "Falló $script" }
}
```

Con la API en ejecución, esta consulta devuelve 50 detalles para el cliente 1:

```powershell
Invoke-RestMethod 'http://localhost:5080/reportes/pedidos?fechaInicio=2024-01-01&fechaFin=2025-12-31&idCliente=1'
```

`fechaInicio` y `fechaFin` son obligatorias (`yyyy-MM-dd`) e inclusivas. `idCliente`, `idCategoria` y `nombreCliente` son opcionales. `nombreCliente` mantiene la búsqueda por subcadena con los comodines de `LIKE`.

Para ver el mismo ejemplo en la consola, elige **Consultar el reporte de pedidos**, acepta las fechas por defecto, indica `1` como ID del cliente y deja vacíos los demás filtros. La consola muestra hasta 20 detalles; en Swagger UI puedes consultar la respuesta completa.

### Línea base y optimización

- [`003`](database/benchmark/003_ReportePedidosOriginal.sql) conserva el procedimiento recibido. SQL Server rechaza su `ORDER BY` porque las claves de orden no aparecen en la proyección del `SELECT DISTINCT`. [`004`](database/benchmark/004_ReportePedidosLineaBase.sql) las incluye en una CTE y las oculta en la salida. Como `IdDetalle` identifica cada fila, esto no cambia la deduplicación.
- [`005`](database/benchmark/005_ReportePedidosOptimizado.sql) compara directamente `FechaPedido` con los límites del rango, elimina el `DISTINCT` redundante, simplifica los filtros opcionales con `OPTION (RECOMPILE)` y sustituye `FORMAT` por `CONVERT` en los idiomas de sesión inglés de EE. UU. y español. Conserva `FORMAT` en los demás idiomas, donde el calendario puede alterar el resultado.
- [`006`](database/benchmark/006_AplicarIndicesReporte.sql) agrega índices de pedidos por fecha y por cliente/fecha, de detalles por pedido y por producto, y de productos por categoría.

### Reproducir y consultar la evidencia

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\database\benchmark\008_MedirReporte.ps1 `
    -DirectorioSalida .local\evidencia-reporte -Repeticiones 3
```

La ruta de salida debe ser nueva. `008` crea una base temporal y la elimina al terminar. Mide la línea base con las claves primarias y la versión optimizada luego de aplicar `006`. Ejecuta un calentamiento por caso y versión. Registra duración y CPU de `QueryTimeStats`, lecturas lógicas (incluido LOB) de `STATISTICS IO` y un plan real por caso y versión. Los tiempos corresponden a SQL Server, sin medir la API.

[`007`](database/benchmark/007_VerificarEquivalencia.sql) compara conteos y todos los valores por `IdDetalle`, incluido el texto por bytes; no verifica orden. Los [resultados guardados](database/benchmark/evidencia/equivalencia.csv) muestran equivalencia en 10 casos, incluidos fin de día, filtros combinados, rango invertido, fecha máxima e idioma tailandés.

Medianas de tres ejecuciones en [SQL Server 2025 Express, compatibilidad 170](database/benchmark/evidencia/entorno.txt), según las [mediciones guardadas](database/benchmark/evidencia/mediciones.csv):

| Caso | Filas | Duración base (ms) | Duración optimizada (ms) | Lecturas base | Lecturas optimizadas |
| --- | ---: | ---: | ---: | ---: | ---: |
| Año 2024 sin filtros | 500 690 | 3 791 | 2 306 | 5 140 | 2 356 205 |
| Un solo día | 1 375 | 1 074 | 14 | 5 140 | 1 217 |
| Cliente 1 | 50 | 1 209 | 0 | 5 140 | 248 |
| Categoría 1 | 2 000 | 181 | 36 | 5 139 | 1 055 |
| Nombre `cliente 0001` | 500 | 1 220 | 7 | 5 140 | 2 468 |

`0 ms` es el valor registrado con resolución de milisegundos. Los casos selectivos redujeron tanto el tiempo como las lecturas. En el rango amplio, el tiempo bajó, pero las lecturas subieron: el [plan optimizado](database/benchmark/evidencia/optimizado-amplio.sqlplan) hace 100 138 búsquedas por pedido y 500 690 búsquedas en cada una de las tablas de productos y categorías, mientras que el [plan base](database/benchmark/evidencia/base-amplio.sqlplan) recorre sus índices agrupados una vez.

La carpeta [`database/benchmark/evidencia/`](database/benchmark/evidencia/) contiene también los planes reales de los demás casos y las estadísticas de IO y tiempo de cada repetición.
