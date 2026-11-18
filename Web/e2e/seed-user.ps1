# Seed the fixed E2E account (e2e / E2ePass!2026) for the web E2E suite.
# Idempotent: creates the user on first run, resets password/enable on later runs.
# Password hash uses Cube's SaltPasswordProvider ($sha512$...) so login works the same as admin.
# Requires PowerShell 7+ (pwsh): the build output is net10 and cannot be loaded by Windows PowerShell 5.1.

param(
    [String]$Root = (Resolve-Path "$PSScriptRoot\..\..").Path,
    [String]$Name = "e2e",
    [String]$Password = "E2ePass!2026",
    [Int32]$RoleId = 3,
    [Switch]$EnableLocalLogin,
    [Switch]$Restore
)

$ErrorActionPreference = "Stop"

$binDir = Join-Path $Root "Bin\Web\net10.0"
$coreDll = Join-Path $binDir "NewLife.Core.dll"
$sqliteDll = Join-Path $binDir "System.Data.SQLite.dll"
$dbPath = Join-Path $Root "Bin\Data\Membership.db"
$stateDir = Join-Path $env:TEMP "newlife-ai-e2e"
$stateFile = Join-Path $stateDir "allowlogin.txt"

if (!(Test-Path $coreDll)) { throw "Missing $coreDll. Build first: dotnet build NewLife.ChatAI\NewLife.ChatAI.csproj -c Release" }
if (!(Test-Path $dbPath)) { throw "Missing $dbPath. Start ChatAI once to create the database." }

$core = [System.Reflection.Assembly]::LoadFrom($coreDll)
$providerType = $core.GetType("NewLife.Security.SaltPasswordProvider")
if ($null -eq $providerType) { throw "SaltPasswordProvider not found. Run this script with pwsh (PowerShell 7+), not Windows PowerShell 5.1." }
$provider = [System.Activator]::CreateInstance($providerType, $true)
$hash = $providerType.GetMethod("Hash").Invoke($provider, @($Password))

Add-Type -Path $sqliteDll
$conn = New-Object System.Data.SQLite.SQLiteConnection("Data Source=$dbPath;Version=3;")
$conn.Open()
try {
    if ($Restore) {
        # Restore AllowLogin to the value captured before the E2E run
        if (Test-Path $stateFile) {
            $original = (Get-Content $stateFile -Raw).Trim()
            $cmd = $conn.CreateCommand()
            $cmd.CommandText = "update Parameter set Value=@v where Category='Cube' and Name='AllowLogin'"
            $null = $cmd.Parameters.AddWithValue("@v", $original)
            $null = $cmd.ExecuteNonQuery()
            Remove-Item $stateFile -Force
            Write-Output "Restored AllowLogin=$original"
        }
        return
    }

    # Optional: allow local password login for the E2E run (dev DB may be SSO-only).
    # The original value is stored so run.ps1 can restore it afterwards.
    if ($EnableLocalLogin) {
        $cmd = $conn.CreateCommand()
        $cmd.CommandText = "select Value from Parameter where Category='Cube' and Name='AllowLogin'"
        $current = $cmd.ExecuteScalar()
        if ($null -eq $current) {
            $cmd = $conn.CreateCommand()
            $cmd.CommandText = "insert into Parameter (Category,Name,Value,Enable) values ('Cube','AllowLogin','true',1)"
            $null = $cmd.ExecuteNonQuery()
            $current = "true"
        }
        if (!(Test-Path $stateDir)) { New-Item -ItemType Directory -Force $stateDir | Out-Null }
        if (!(Test-Path $stateFile)) { Set-Content -Path $stateFile -Value $current -NoNewline }
        $cmd = $conn.CreateCommand()
        $cmd.CommandText = "update Parameter set Value='true' where Category='Cube' and Name='AllowLogin'"
        $null = $cmd.ExecuteNonQuery()
        Write-Output "Enabled local password login (previous AllowLogin=$current)"
    }

    $cmd = $conn.CreateCommand()
    $cmd.CommandText = "select count(*) from User where Name=@n"
    $null = $cmd.Parameters.AddWithValue("@n", $Name)
    $exists = [int]$cmd.ExecuteScalar()

    if ($exists -eq 0) {
        $cmd = $conn.CreateCommand()
        $cmd.CommandText = "insert into User (Name,Password,DisplayName,Enable,RoleID,RegisterTime,UpdateTime) values (@n,@p,@d,1,@r,@t,@t)"
        $null = $cmd.Parameters.AddWithValue("@n", $Name)
        $null = $cmd.Parameters.AddWithValue("@p", $hash)
        $null = $cmd.Parameters.AddWithValue("@d", "E2E User")
        $null = $cmd.Parameters.AddWithValue("@r", $RoleId)
        $null = $cmd.Parameters.AddWithValue("@t", (Get-Date).ToString("yyyy-MM-dd HH:mm:ss"))
        $null = $cmd.ExecuteNonQuery()
        Write-Output "Created E2E user: $Name"
    }
    else {
        $cmd = $conn.CreateCommand()
        $cmd.CommandText = "update User set Password=@p,Enable=1,RoleID=@r where Name=@n"
        $null = $cmd.Parameters.AddWithValue("@p", $hash)
        $null = $cmd.Parameters.AddWithValue("@r", $RoleId)
        $null = $cmd.Parameters.AddWithValue("@n", $Name)
        $null = $cmd.ExecuteNonQuery()
        Write-Output "Updated E2E user: $Name"
    }
}
finally {
    $conn.Close()
}
