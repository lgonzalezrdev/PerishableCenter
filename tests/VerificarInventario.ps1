param(
    [string]$BaseUrl = 'https://localhost:7161'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Net.Http

function Enviar-Json([string]$Metodo, [string]$Ruta, [hashtable]$Datos) {
    Invoke-RestMethod -Method $Metodo -Uri "$BaseUrl$Ruta" -ContentType 'application/json' `
        -Body (ConvertTo-Json -InputObject $Datos -Depth 5)
}

function Verificar([bool]$Condicion, [string]$Mensaje) {
    if (-not $Condicion) {
        throw $Mensaje
    }
}

function Ejecutar-OperacionesConcurrentes([string]$PrimeraRuta, [string]$SegundaRuta) {
    $clienteA = [System.Net.Http.HttpClient]::new()
    $clienteB = [System.Net.Http.HttpClient]::new()
    try {
        $tareaA = $clienteA.PostAsync("$BaseUrl$PrimeraRuta", $null)
        $tareaB = $clienteB.PostAsync("$BaseUrl$SegundaRuta", $null)
        $respuestaA = $tareaA.GetAwaiter().GetResult()
        $respuestaB = $tareaB.GetAwaiter().GetResult()
        try {
            [int]$respuestaA.StatusCode
            [int]$respuestaB.StatusCode
        }
        finally {
            $respuestaA.Dispose()
            $respuestaB.Dispose()
        }
    }
    finally {
        $clienteA.Dispose()
        $clienteB.Dispose()
    }
}

$producto = Enviar-Json 'POST' '/productos' @{ nombre = 'Producto para carrera'; precio = 2.50; stock = 10 }
$linea = @{ productoId = $producto.id; cantidad = 7 }
$pedidoA = Enviar-Json 'POST' '/pedidos' @{ detalles = @($linea) }
$pedidoB = Enviar-Json 'POST' '/pedidos' @{ detalles = @($linea) }

$codigos = Ejecutar-OperacionesConcurrentes "/pedidos/$($pedidoA.id)/confirmar" "/pedidos/$($pedidoB.id)/confirmar"
Verificar (($codigos | Sort-Object) -join ',' -eq '204,409') "La confirmacion concurrente devolvio: $codigos"

$estadoA = Invoke-RestMethod "$BaseUrl/pedidos/$($pedidoA.id)"
$estadoB = Invoke-RestMethod "$BaseUrl/pedidos/$($pedidoB.id)"
Verificar ((@($estadoA.estado, $estadoB.estado) | Sort-Object) -join ',' -eq 'confirmado,pendiente') `
    "Se esperaba un pedido confirmado y otro pendiente."
$ganador = @($estadoA, $estadoB) | Where-Object estado -eq 'confirmado'
$perdedor = @($estadoA, $estadoB) | Where-Object estado -eq 'pendiente'

$existencia = Invoke-RestMethod "$BaseUrl/inventario/existencias/$($producto.id)"
$movimientos = Invoke-RestMethod "$BaseUrl/inventario/movimientos?productoId=$($producto.id)"
Verificar ($existencia.stock -eq 3) "Deben quedar 3 unidades."
Verificar ($movimientos.Count -eq 1 -and $movimientos[0].pedidoId -eq $ganador.id -and
    $movimientos[0].tipo -eq 'salida' -and $movimientos[0].cantidad -eq -7) "Se esperaba una sola salida de 7."

Invoke-RestMethod -Method Post "$BaseUrl/pedidos/$($ganador.id)/confirmar"
$codigos = Ejecutar-OperacionesConcurrentes "/pedidos/$($ganador.id)/cancelar" "/pedidos/$($ganador.id)/cancelar"
Verificar (($codigos -join ',') -eq '204,204') "La cancelacion concurrente devolvio: $codigos"
Invoke-RestMethod -Method Post "$BaseUrl/pedidos/$($perdedor.id)/cancelar"

$existencia = Invoke-RestMethod "$BaseUrl/inventario/existencias/$($producto.id)"
$movimientos = Invoke-RestMethod "$BaseUrl/inventario/movimientos?productoId=$($producto.id)"
$estadoGanador = Invoke-RestMethod "$BaseUrl/pedidos/$($ganador.id)"
$estadoPerdedor = Invoke-RestMethod "$BaseUrl/pedidos/$($perdedor.id)"
Verificar ($estadoGanador.estado -eq 'cancelado' -and $estadoPerdedor.estado -eq 'cancelado') `
    "Ambos pedidos deben quedar cancelados."
Verificar ($existencia.stock -eq 10) "El stock debe volver a 10."
Verificar ($movimientos.Count -eq 2 -and $movimientos[1].pedidoId -eq $ganador.id -and
    $movimientos[1].tipo -eq 'restitucion' -and $movimientos[1].cantidad -eq 7) `
    "Se esperaba exactamente una salida y una restitucion del ganador."

$segundoProducto = Enviar-Json 'POST' '/productos' @{ nombre = 'Producto sin stock'; precio = 3; stock = 0 }
$pedidoMultiple = Enviar-Json 'POST' '/pedidos' @{ detalles = @(
    $linea,
    @{ productoId = $segundoProducto.id; cantidad = 1 }
) }
$codigos = Ejecutar-OperacionesConcurrentes "/pedidos/$($pedidoMultiple.id)/confirmar" `
    "/pedidos/$($pedidoMultiple.id)/confirmar"
Verificar (($codigos -join ',') -eq '409,409') "El pedido con stock insuficiente devolvio: $codigos"
$existencia = Invoke-RestMethod "$BaseUrl/inventario/existencias/$($producto.id)"
$estadoMultiple = Invoke-RestMethod "$BaseUrl/pedidos/$($pedidoMultiple.id)"
$movimientos = Invoke-RestMethod "$BaseUrl/inventario/movimientos?pedidoId=$($pedidoMultiple.id)"
Verificar ($existencia.stock -eq 10 -and $estadoMultiple.estado -eq 'pendiente' -and $movimientos.Count -eq 0) `
    "El fallo del segundo producto debe revertir el descuento del primero y preservar el estado y los movimientos."

$productoActualizado = Enviar-Json 'PUT' "/productos/$($segundoProducto.id)" `
    @{ nombre = 'Producto reabastecido'; precio = 4; stock = 1 }
Verificar ($productoActualizado.stock -eq 1 -and $productoActualizado.precio -eq 4) "No se actualizo el producto."
$codigos = Ejecutar-OperacionesConcurrentes "/pedidos/$($pedidoMultiple.id)/confirmar" `
    "/pedidos/$($pedidoMultiple.id)/confirmar"
Verificar (($codigos -join ',') -eq '204,204') "El reintento concurrente devolvio: $codigos"
$movimientos = Invoke-RestMethod "$BaseUrl/inventario/movimientos?pedidoId=$($pedidoMultiple.id)"
$estadoMultiple = Invoke-RestMethod "$BaseUrl/pedidos/$($pedidoMultiple.id)"
$existencia = Invoke-RestMethod "$BaseUrl/inventario/existencias/$($producto.id)"
$segundaExistencia = Invoke-RestMethod "$BaseUrl/inventario/existencias/$($segundoProducto.id)"
Verificar ($estadoMultiple.estado -eq 'confirmado' -and $movimientos.Count -eq 2 -and
    $existencia.stock -eq 3 -and $segundaExistencia.stock -eq 0 -and
    $estadoMultiple.detalles[1].precioUnitario -eq 3) "Se esperaban dos salidas y conservar el precio original."

Write-Output 'Inventario verificado: carrera 204/409, stock 10 -> 3 -> 10, salida y restitucion unicas, rollback y reintento.'
