param(
    [Parameter(Mandatory)]
    [ValidatePattern('^[a-zA-Z0-9][a-zA-Z0-9-]*\.database\.windows\.net$')]
    [string]$AzureServer,

    [Parameter(Mandatory)]
    [ValidateNotNullOrEmpty()]
    [string]$Database,

    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version = '1.0.0',

    [string]$InnoCompiler = 'ISCC.exe'
)

$ErrorActionPreference = 'Stop'
$compiler = (Get-Command $InnoCompiler -CommandType Application -ErrorAction Stop).Source
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    if ([string]::IsNullOrWhiteSpace($Database)) { throw 'Az adatbázis neve üres.' }

    $connectionSource = Get-Content -LiteralPath 'TFM-ACCOUNTING.Data/AccountingDatabase.cs' -Raw
    if ($connectionSource -match '(?i)\b(?:Password|Pwd)\s*=') {
        throw 'A forráskódban jelszót tartalmazó kapcsolati beállítás szerepel. A telepítőhöz a jelszómentes fejlesztői alapbeállítás szükséges.'
    }

    $output = (New-Item -ItemType Directory -Force 'artifacts/production').FullName
    $publish = (New-Item -ItemType Directory (Join-Path $output ("publish-" + [guid]::NewGuid().ToString('N')))).FullName
    dotnet publish TFM-ACCOUNTING.Desktop/TFM-ACCOUNTING.Desktop.csproj -c Release -r win-x64 --self-contained true -p:Version=$Version -p:UseSharedCompilation=false -m:1 -o $publish
    if ($LASTEXITCODE -ne 0) { throw 'Az alkalmazás publikálása nem sikerült.' }

    $configuration = @{ server = $AzureServer; database = $Database.Trim() } | ConvertTo-Json
    [IO.File]::WriteAllText((Join-Path $publish 'azure-database.json'), $configuration)

    & $compiler /Qp "/DAppVersion=$Version" "/DPublishDir=$publish" "/DSetupOutput=$output" 'installer/TFM-Accounting.iss'
    if ($LASTEXITCODE -ne 0) { throw 'A telepítő fordítása nem sikerült.' }
    Get-Item (Join-Path $output "TFM-Accounting-$Version-Setup.exe")
}
finally {
    Pop-Location
}
