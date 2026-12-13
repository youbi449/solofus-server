<#
.SYNOPSIS
  Installe les bases Solofus (stump_auth + stump_world) depuis SQL/install/.

.DESCRIPTION
  Charge 01_stump_auth.sql puis 02_stump_world.sql.gz dans un MySQL 8.x.
  ATTENTION : les dumps font DROP TABLE puis CREATE TABLE. Toute base
  stump_auth / stump_world existante est donc ECRASEE.

.EXAMPLE
  .\SQL\install.ps1 -Password "mon-mot-de-passe"
  .\SQL\install.ps1 -MysqlHost 127.0.0.1 -Port 3307 -User root
#>
[CmdletBinding()]
param(
    [string]$MysqlHost = "127.0.0.1",
    [int]$Port = 3306,
    [string]$User = "root",
    # Si absent : variable d'environnement MYSQL_PWD, sinon saisie masquee.
    [string]$Password,
    # Dossier contenant mysql.exe. Si absent : PATH puis "C:\Program Files\MySQL".
    [string]$MysqlBin
)

$ErrorActionPreference = "Stop"
$installDir = Join-Path $PSScriptRoot "install"

function Find-Mysql {
    if ($MysqlBin) {
        $p = Join-Path $MysqlBin "mysql.exe"
        if (Test-Path -LiteralPath $p) { return $p }
        throw "mysql.exe introuvable dans $MysqlBin"
    }
    $cmd = Get-Command mysql.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $found = Get-ChildItem "C:\Program Files\MySQL" -Recurse -Filter mysql.exe -ErrorAction SilentlyContinue |
        Select-Object -First 1
    if ($found) { return $found.FullName }
    throw "mysql.exe introuvable. Installe MySQL 8.x ou passe -MysqlBin."
}

function Invoke-MysqlFile([string]$MysqlExe, [string]$File) {
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $MysqlExe
    $psi.Arguments = "--no-defaults --protocol=tcp -h$MysqlHost -P$Port -u$User --default-character-set=utf8mb4 --max-allowed-packet=256M"
    $psi.UseShellExecute = $false
    $psi.RedirectStandardInput = $true
    $psi.RedirectStandardError = $true
    $psi.EnvironmentVariables["MYSQL_PWD"] = $script:PlainPassword

    $proc = [System.Diagnostics.Process]::Start($psi)
    $fileStream = [System.IO.File]::OpenRead($File)
    try {
        $source = if ($File.EndsWith(".gz")) {
            New-Object System.IO.Compression.GZipStream($fileStream, [System.IO.Compression.CompressionMode]::Decompress)
        } else { $fileStream }
        # stderr est lu en tache de fond pour ne jamais bloquer mysql.
        $errTask = $proc.StandardError.ReadToEndAsync()
        $source.CopyTo($proc.StandardInput.BaseStream)
        $proc.StandardInput.Close()
        $proc.WaitForExit()
        $err = $errTask.GetAwaiter().GetResult()
    } finally {
        $fileStream.Dispose()
    }
    if ($proc.ExitCode -ne 0) { throw "mysql a echoue sur $File : $err" }
}

if (-not $Password) { $Password = $env:MYSQL_PWD }
if (-not $Password) {
    $secure = Read-Host "Mot de passe MySQL de '$User' (vide = aucun)" -AsSecureString
    $Password = [Runtime.InteropServices.Marshal]::PtrToStringAuto(
        [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))
}
$script:PlainPassword = $Password

$mysql = Find-Mysql
Write-Host "mysql : $mysql  ->  ${MysqlHost}:$Port (user $User)"

Write-Host "[1/2] stump_auth ..."
Invoke-MysqlFile $mysql (Join-Path $installDir "01_stump_auth.sql")
Write-Host "[2/2] stump_world (~230 Mo decompresses, 1 a 3 minutes) ..."
Invoke-MysqlFile $mysql (Join-Path $installDir "02_stump_world.sql.gz")

Write-Host ""
Write-Host "OK. Compte de test : login 'test', mot de passe 'test' (role Administrator)."
Write-Host "Change-le avant d'exposer le serveur."
