$ErrorActionPreference = 'Stop'

dotnet build EvoCompanion.sln -c Release -warnaserror
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

dotnet test EvoCompanion.sln -c Release --no-build --filter "Category!=Manual&Category!=Soak"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
