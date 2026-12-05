$ErrorActionPreference = 'Stop'

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The 64-bit .NET Framework 4.x C# compiler was not found. See BUILD.md.'
}

Push-Location -LiteralPath $PSScriptRoot
try {
    $build = New-Item -ItemType Directory -Path 'build' -Force
    $exe = Join-Path $build.FullName 'Withered-World-Draconian-Quest-Full-Game.exe'
    $compilerArgs = @(
        '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:65001',
        '/define:FULL_GAME', '/win32icon:DraconianQuest.ico',
        '/resource:DraconianQuest.ico,QuestIcon', '/resource:FullTestHook.bin,FullTestHook',
        ('/out:' + $exe),
        'ChallengePanel.cs', 'FullGameSession.cs', 'FullTestEngine.cs'
    )
    & $compiler @compilerArgs
    if ($LASTEXITCODE -ne 0) {
        throw "The C# compiler failed with exit code $LASTEXITCODE."
    }
    Copy-Item -LiteralPath 'Readme.txt' -Destination $build.FullName
    Write-Output "Built $exe"
} finally {
    Pop-Location
}
