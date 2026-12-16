param(
    [Parameter(Mandatory)]
    [string] $RuntimeVersion,

    [Parameter(Mandatory)]
    [string] $OutputDirectory
)

$ErrorActionPreference = 'Stop'
if ($RuntimeVersion -notmatch '^10\.0\.\d+$') {
    throw 'Specify a supported .NET 10 servicing version, for example 10.0.15.'
}

$vswhere = Join-Path "${env:ProgramFiles(x86)}" 'Microsoft Visual Studio\Installer\vswhere.exe'
$msbuild = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\Current\Bin\amd64\MSBuild.exe'
if (-not $msbuild) {
    throw 'Visual Studio MSBuild with .NET desktop build tools is required to resolve the Windows COM references.'
}

$destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
if (Test-Path -LiteralPath $destination) {
    throw "Choose a new output directory. '$destination' already exists."
}

$destinationParent = Split-Path -Parent $destination
New-Item -ItemType Directory -Path $destinationParent -Force | Out-Null
$staging = Join-Path $destinationParent ('dfp-publish-' + [guid]::NewGuid().ToString('N'))
$appOutput = Join-Path $staging 'App'
$cliOutput = Join-Path $staging 'CLI'
New-Item -ItemType Directory -Path $staging | Out-Null

function Publish-Project($Project, $Output) {
    & $msbuild $Project /restore /t:Publish /nologo /v:minimal /p:Configuration=Release `
        /p:TargetFramework=net10.0-windows7.0 /p:RuntimeIdentifier=win-x64 "/p:RuntimeFrameworkVersion=$RuntimeVersion" `
        /p:SelfContained=true /p:PublishSingleFile=false /p:PublishTrimmed=false /p:DebugSymbols=false /p:DebugType=None `
        "/p:PublishDir=$Output"
    if ($LASTEXITCODE -ne 0) { throw "Publish failed for '$Project'." }
}

function Copy-PackageNotice($Package, $FileName, $DestinationName) {
    foreach ($root in $assets.packageFolders.PSObject.Properties.Name) {
        $file = Join-Path (Join-Path $root $Package) $FileName
        if (Test-Path -LiteralPath $file -PathType Leaf) {
            Copy-Item -LiteralPath $file -Destination (Join-Path $notices $DestinationName)
            return
        }
    }
    throw "Missing dependency notice '$FileName' from '$Package'."
}

try {
    $appProject = Join-Path $PSScriptRoot 'Desktop Frames\Desktop Frames.csproj'
    Publish-Project $appProject $appOutput
    Publish-Project (Join-Path $PSScriptRoot 'dfp\dfp.csproj') $cliOutput
    foreach ($file in 'dfp.exe', 'dfp.dll', 'dfp.deps.json', 'dfp.runtimeconfig.json') {
        Copy-Item -LiteralPath (Join-Path $cliOutput $file) -Destination $appOutput
    }

    foreach ($name in 'Desktop Frames', 'dfp') {
        $runtimeConfig = Get-Content -LiteralPath (Join-Path $appOutput "$name.runtimeconfig.json") -Raw | ConvertFrom-Json
        $runtime = $runtimeConfig.runtimeOptions.includedFrameworks |
            Where-Object name -EQ 'Microsoft.NETCore.App'
        if ($runtime.version -ne $RuntimeVersion) { throw "'$name' does not include the expected local runtime." }
    }
    foreach ($file in 'Desktop Frames.exe', 'Desktop Frames.dll', 'coreclr.dll', 'hostfxr.dll', 'PresentationFramework.dll',
        'Licenses\Desktop Frames Plus.txt', 'Licenses\BirdyFences-MIT.txt', 'Licenses\Markdig-LICENSE.txt') {
        if (-not (Test-Path -LiteralPath (Join-Path $appOutput $file) -PathType Leaf)) {
            throw "Missing published file '$file'."
        }
    }

    $assetsPath = Join-Path $PSScriptRoot 'Desktop Frames\obj\project.assets.json'
    $assets = Get-Content -LiteralPath $assetsPath -Raw | ConvertFrom-Json
    $notices = Join-Path $appOutput 'Licenses'
    $libraries = $assets.libraries.PSObject.Properties.Name
    $naudio = $libraries -like 'NAudio/*'
    $newtonsoft = $libraries -like 'Newtonsoft.Json/*'
    Copy-PackageNotice $naudio.ToLowerInvariant() 'license.txt' 'NAudio.txt'
    Copy-PackageNotice $newtonsoft.ToLowerInvariant() 'LICENSE.md' 'Newtonsoft.Json.md'
    $corePackage = "microsoft.netcore.app.runtime.win-x64/$RuntimeVersion"
    Copy-PackageNotice $corePackage 'LICENSE.TXT' 'Microsoft.NETCore.App.txt'
    Copy-PackageNotice $corePackage 'THIRD-PARTY-NOTICES.TXT' 'Microsoft.NETCore.App-ThirdPartyNotices.txt'
    Copy-PackageNotice "microsoft.windowsdesktop.app.runtime.win-x64/$RuntimeVersion" 'LICENSE' 'Microsoft.WindowsDesktop.App.txt'

    $cliVersion = & (Join-Path $appOutput 'dfp.exe') --version
    if ($LASTEXITCODE -ne 0) { throw 'The packaged CLI could not start.' }
    if (Test-Path -LiteralPath $destination) { throw "The output directory '$destination' was created during publish." }
    Move-Item -LiteralPath $appOutput -Destination $destination
    Write-Output "Published $cliVersion with .NET $RuntimeVersion (win-x64) to '$destination'."
}
finally {
    $resolvedStaging = (Resolve-Path -LiteralPath $staging).Path
    if ((Split-Path -Parent $resolvedStaging) -eq (Resolve-Path -LiteralPath $destinationParent).Path -and
        (Split-Path -Leaf $resolvedStaging) -match '^dfp-publish-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $resolvedStaging -Recurse -Force
    }
}
