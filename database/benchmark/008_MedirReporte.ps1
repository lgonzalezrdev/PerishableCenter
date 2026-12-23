# Ejecutar con Windows PowerShell. La instancia debe permitir crear bases.
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$DirectorioSalida,
    [string]$Servidor = '(localdb)\MSSQLLocalDB',
    [ValidateRange(1, 30)]
    [int]$Repeticiones = 3
)

$ErrorActionPreference = 'Stop'
$base = 'perishable_center_evidencia_' + [guid]::NewGuid().ToString('N')
$conexion = [System.Data.SqlClient.SqlConnection]::new(
    "Data Source=$Servidor;Initial Catalog=master;Integrated Security=True;Pooling=False")
$mensajes = [System.Collections.Generic.List[string]]::new()
$conexion.add_InfoMessage({
    param($emisor, $evento)
    foreach ($mensaje in $evento.Errors) {
        $mensajes.Add($mensaje.Message)
    }
})

$casos = @'
Caso,FechaInicio,FechaFin,IdCliente,IdCategoria,NombreCliente,Idioma,Medir,FilasEsperadas
amplio,2024-01-01,2024-12-31,,,,us_english,si,
dia_limite,2024-01-01,2024-01-01,,,,us_english,si,
cliente,2024-01-01,2025-12-31,1,,,us_english,si,50
categoria,2024-01-01,2025-12-31,,1,,us_english,si,2000
nombre,2024-01-01,2025-12-31,,,cliente 0001,us_english,si,500
combinado,2024-01-01,2024-01-01,1,1,cLiEnTe 0000_,us_english,no,1
sin_filas,2024-01-01,2025-12-31,20001,,,us_english,no,0
rango_invertido,2024-01-02,2024-01-01,,,,us_english,no,0
fecha_maxima,2024-01-01,9999-12-31,1,,,us_english,no,50
idioma_tailandes,2024-01-01,2025-12-31,1,,,Thai,no,50
'@ | ConvertFrom-Csv

function Nuevo-Comando([string]$Sql) {
    $comando = $conexion.CreateCommand()
    $comando.CommandText = $Sql
    $comando.CommandTimeout = 300
    $comando
}

function Ejecutar-Sql([string]$Sql) {
    $comando = Nuevo-Comando $Sql
    try { [void]$comando.ExecuteNonQuery() }
    finally { $comando.Dispose() }
}

function Ejecutar-Script([string]$Nombre) {
    $contenido = [IO.File]::ReadAllText((Join-Path $PSScriptRoot $Nombre))
    $contenido = $contenido.Replace('perishable_center_benchmark', $base)
    foreach ($lote in ($contenido -split '(?im)^\s*GO[ \t]*\r?$')) {
        if (-not [string]::IsNullOrWhiteSpace($lote)) {
            Ejecutar-Sql $lote
        }
    }
}

function Agregar-Parametros($Comando, $Caso) {
    $Comando.Parameters.Add('@FechaInicio', [Data.SqlDbType]::Date).Value =
        [datetime]::ParseExact($Caso.FechaInicio, 'yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture)
    $Comando.Parameters.Add('@FechaFin', [Data.SqlDbType]::Date).Value =
        [datetime]::ParseExact($Caso.FechaFin, 'yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture)
    foreach ($campo in 'IdCliente', 'IdCategoria') {
        $parametro = $Comando.Parameters.Add("@$campo", [Data.SqlDbType]::Int)
        $parametro.Value = if ($Caso.$campo -eq '') { [DBNull]::Value } else { [int]$Caso.$campo }
    }
    $parametro = $Comando.Parameters.Add('@NombreCliente', [Data.SqlDbType]::VarChar, 150)
    $parametro.Value = if ($Caso.NombreCliente -eq '') { [DBNull]::Value } else { $Caso.NombreCliente }
}

function Medir-Reporte([string]$Version, [string]$Procedimiento) {
    $comando = Nuevo-Comando "EXEC dbo.$Procedimiento @FechaInicio, @FechaFin, @IdCliente, @IdCategoria, @NombreCliente;"
    $estadisticas = [System.Collections.Generic.List[string]]::new()
    try {
        foreach ($caso in ($casos | Where-Object Medir -eq 'si')) {
            $comando.Parameters.Clear()
            Agregar-Parametros $comando $caso
            # Una ejecucion de calentamiento por caso, sin instrumentacion.
            Ejecutar-Sql 'SET STATISTICS IO OFF; SET STATISTICS TIME OFF; SET STATISTICS XML OFF;'
            [void]$comando.ExecuteNonQuery()
            Ejecutar-Sql 'SET STATISTICS IO ON; SET STATISTICS TIME ON; SET STATISTICS XML ON;'

            foreach ($repeticion in 1..$Repeticiones) {
                $mensajes.Clear()
                $planXml = $null
                $lector = $comando.ExecuteReader()
                try {
                    do {
                        # NextResult consume el reporte sin renderizar sus filas.
                        if ($lector.FieldCount -eq 1 -and
                            $lector.GetName(0) -eq 'Microsoft SQL Server 2005 XML Showplan' -and $lector.Read()) {
                            $planXml = $lector.GetString(0)
                        }
                    } while ($lector.NextResult())
                }
                finally { $lector.Dispose() }

                if (-not $planXml) { throw "No se recibio el plan real de $Version/$($caso.Caso)." }
                $plan = [xml]$planXml
                $ns = [System.Xml.XmlNamespaceManager]::new($plan.NameTable)
                $ns.AddNamespace('p', $plan.DocumentElement.NamespaceURI)
                $tiempos = $plan.SelectNodes('//p:QueryPlan/p:QueryTimeStats', $ns)
                if ($tiempos.Count -ne 1) { throw "Se esperaba un plan del reporte en $Version/$($caso.Caso)." }

                $textoEstadisticas = ($mensajes -join "`r`n") -replace '(?m)[ \t]+(?=\r?$)', ''
                $lecturas = [regex]::Matches($textoEstadisticas, 'logical reads (\d+)')
                if ($lecturas.Count -eq 0) { throw "No se recibieron estadisticas de IO." }
                $lecturasTotales = ($lecturas | ForEach-Object { [long]$_.Groups[1].Value } | Measure-Object -Sum).Sum
                if ($repeticion -eq 1) {
                    $plan.Save((Join-Path $salida "$Version-$($caso.Caso).sqlplan"))
                }
                $estadisticas.Add("Caso: $($caso.Caso); repeticion: $repeticion`r`n$textoEstadisticas")

                [pscustomobject]@{
                    Version = $Version
                    Caso = $caso.Caso
                    Repeticion = $repeticion
                    DuracionMs = [long]$tiempos[0].ElapsedTime
                    CpuMs = [long]$tiempos[0].CpuTime
                    LecturasLogicas = [long]$lecturasTotales
                }
            }
        }
        ($estadisticas -join "`r`n`r`n") |
            Set-Content -Encoding UTF8 (Join-Path $salida "estadisticas-$Version.txt")
    }
    finally {
        $comando.Dispose()
        Ejecutar-Sql 'SET STATISTICS IO OFF; SET STATISTICS TIME OFF; SET STATISTICS XML OFF;'
    }
}

$salida = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($DirectorioSalida)
if (Test-Path -LiteralPath $salida) { throw "El directorio de salida ya existe: $salida" }
[void](New-Item -ItemType Directory -Path $salida)

try {
    $conexion.Open()
    Ejecutar-Script '001_CrearBaseBenchmark.sql'
    Ejecutar-Script '002_GenerarDatosReferencia.sql'
    Ejecutar-Script '004_ReportePedidosLineaBase.sql'
    Ejecutar-Script '005_ReportePedidosOptimizado.sql'
    Ejecutar-Sql "SET LANGUAGE us_english;"

    $comando = Nuevo-Comando @'
SELECT CONCAT(@@VERSION, CHAR(13), CHAR(10), 'Compatibilidad: ', compatibility_level,
              '; Intercalacion: ', collation_name)
FROM sys.databases WHERE database_id = DB_ID();
'@
    try { $entorno = $comando.ExecuteScalar() }
    finally { $comando.Dispose() }

    @(
        "UTC: $([datetime]::UtcNow.ToString('o'))"
        ($entorno -split '\r?\n' | ForEach-Object { $_.TrimEnd() })
        "Repeticiones por caso y version: $Repeticiones (despues de un calentamiento)"
        'Linea base con las PK del esquema 001; optimizado despues de aplicar los indices 006.'
        'Duracion y CPU de QueryTimeStats; lecturas logicas de STATISTICS IO (incluye LOB).'
        'Planes reales de la primera repeticion; estadisticas del servidor de cada repeticion.'
    ) | Set-Content -Encoding UTF8 (Join-Path $salida 'entorno.txt')

    $medicionesBase = Medir-Reporte 'base' 'sp_ReportePedidos'
    Ejecutar-Script '006_AplicarIndicesReporte.sql'
    $medicionesOptimizadas = Medir-Reporte 'optimizado' 'sp_ReportePedidosOptimizado'
    $medicionesBase + $medicionesOptimizadas |
        Export-Csv -NoTypeInformation -Encoding UTF8 (Join-Path $salida 'mediciones.csv')

    $comando = Nuevo-Comando ([IO.File]::ReadAllText((Join-Path $PSScriptRoot '007_VerificarEquivalencia.sql')))
    try {
        $casos | ForEach-Object {
            $caso = $_
            Ejecutar-Sql "SET LANGUAGE $($caso.Idioma);"
            $comando.Parameters.Clear()
            Agregar-Parametros $comando $caso
            try { $filas = $comando.ExecuteScalar() }
            catch { throw "Fallo la equivalencia en $($caso.Caso): $_" }
            if ($caso.FilasEsperadas -ne '' -and $filas -ne [long]$caso.FilasEsperadas) {
                throw "Conteo inesperado en $($caso.Caso): $filas."
            }
            $caso | Select-Object *, @{Name = 'FilasVerificadas'; Expression = { $filas }}
        } | Export-Csv -NoTypeInformation -Encoding UTF8 (Join-Path $salida 'equivalencia.csv')
    }
    finally { $comando.Dispose() }
}
finally {
    try {
        if ($conexion.State -eq [Data.ConnectionState]::Open) {
            Ejecutar-Sql "USE [master]; IF DB_ID(N'$base') IS NOT NULL DROP DATABASE [$base];"
        }
    }
    finally { $conexion.Dispose() }
}
