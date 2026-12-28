$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

$commands = @(".read create.sql")

$commands += Get-ChildItem "./migrations" -Filter "*.sql" -File |
    Sort-Object Name |
    ForEach-Object {
        '.read "migrations/' + $_.Name + '"'
    }

$commands += ".read test.sql"

$commands | sqlite3 -bail ":memory:"
exit $LASTEXITCODE