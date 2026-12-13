param(
    [string] $OutputDirectory,
    [string] $BuildWorkspace,
    [version] $TestVersion,
    [switch] $OpenPublisher,
    [switch] $ReportOutput
)

$ErrorActionPreference = 'Stop'
$versionFile = [xml](Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Directory.Build.props') -Raw)
$buildVersion = if ($TestVersion) { $TestVersion } else { [version]$versionFile.Project.PropertyGroup.Version }
$artifacts = Join-Path $PSScriptRoot '.artifacts'
$defaultRelease = Join-Path $artifacts 'Release'
$defaultWork = Join-Path $artifacts 'Build Work'
$buildName = "$buildVersion"
for ($attempt = 2; (!$OutputDirectory -and (Test-Path -LiteralPath (Join-Path $defaultRelease $buildName))) -or
    (!$BuildWorkspace -and (Test-Path -LiteralPath (Join-Path $defaultWork $buildName))); $attempt++) {
    $buildName = "$buildVersion-$attempt"
}
if (!$OutputDirectory) { $OutputDirectory = Join-Path $defaultRelease $buildName }
if (!$BuildWorkspace) { $BuildWorkspace = Join-Path $defaultWork $buildName }

$package = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$work = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($BuildWorkspace)
$package = [IO.Path]::TrimEndingDirectorySeparator($package)
$work = [IO.Path]::TrimEndingDirectorySeparator($work)
$comparison = [StringComparison]::OrdinalIgnoreCase
if ($package.Equals($work, $comparison) -or $package.StartsWith($work + '\', $comparison) -or
    $work.StartsWith($package + '\', $comparison)) {
    throw 'Choose separate output and build workspace directories.'
}
foreach ($directory in $package, $work) {
    if (Test-Path -LiteralPath $directory) { throw "Choose a new directory. '$directory' already exists." }
}

$vswhere = Join-Path "${env:ProgramFiles(x86)}" 'Microsoft Visual Studio\Installer\vswhere.exe'
$msbuild = if (Test-Path -LiteralPath $vswhere -PathType Leaf) {
    & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\Current\Bin\amd64\MSBuild.exe' |
        Select-Object -First 1
}
if (-not $msbuild) {
    throw 'Visual Studio MSBuild with .NET desktop development tools is required for the Windows COM references.'
}

New-Item -ItemType Directory -Path $work -Force | Out-Null
$app = Join-Path $work 'App'
$cli = Join-Path $work 'CLI'
$appObj = Join-Path $work 'App-obj'
$cliObj = Join-Path $work 'CLI-obj'

function Build-Project($Project, $Output, $Intermediates, $Name, [switch] $KeepProjectVersion) {
    $log = Join-Path $work "$Name.log"
    Write-Host "Building $Name"
    $versionArguments = if ($TestVersion -and !$KeepProjectVersion) { @("/p:Version=$TestVersion", "/p:AssemblyVersion=$TestVersion", "/p:FileVersion=$TestVersion") } else { @() }
    & $msbuild $Project /restore /m /nologo /v:minimal /p:Configuration=Release /p:SelfContained=false `
        "/p:OutDir=$Output" "/p:BaseIntermediateOutputPath=$Intermediates/" @versionArguments *> $log
    if ($LASTEXITCODE -ne 0) {
        Get-Content -LiteralPath $log -Tail 25
        throw "The $Name build failed. See '$log'."
    }
}

Build-Project (Join-Path $PSScriptRoot 'Desktop Frames\Desktop Frames.csproj') $app $appObj 'Desktop Frames'
Build-Project (Join-Path $PSScriptRoot 'dfp\dfp.csproj') $cli $cliObj 'dfp'
$updater = Join-Path $work 'Updater'
Build-Project (Join-Path $PSScriptRoot 'UpdateTransport\dfp-update.csproj') $updater (Join-Path $work 'Updater-obj') 'dfp-update'
foreach ($file in 'dfp-update.exe', 'dfp-update.dll', 'dfp-update.runtimeconfig.json', 'dfp-update.deps.json') {
    Copy-Item -LiteralPath (Join-Path $updater $file) -Destination $app
}

$cliFiles = 'dfp.exe', 'dfp.dll', 'dfp.runtimeconfig.json', 'dfp.deps.json'
foreach ($file in $cliFiles) {
    Copy-Item -LiteralPath (Join-Path $cli $file) -Destination $app
}
foreach ($name in 'Desktop Frames', 'dfp', 'dfp-update') {
    $runtimeFile = Join-Path $app "$name.runtimeconfig.json"
    $runtime = (Get-Content -LiteralPath $runtimeFile -Raw | ConvertFrom-Json).runtimeOptions
    $frameworks = @((@($runtime.framework) + @($runtime.frameworks)) | Where-Object { $_ })
    if ($runtime.includedFrameworks -or $frameworks.Count -eq 0 -or
        @($frameworks | Where-Object version -NotMatch '^8\.').Count -ne 0) {
        throw "'$name' must use the installed .NET 8 runtime in a standard Release."
    }
}

$notices = Join-Path $app 'Licenses'
foreach ($file in 'Desktop Frames Plus.txt', 'BirdyFences-MIT.txt', 'Markdig-LICENSE.txt') {
    if (-not (Test-Path -LiteralPath (Join-Path $notices $file) -PathType Leaf)) {
        throw "Missing license notice '$file'."
    }
}
$assets = Get-Content -LiteralPath (Join-Path $appObj 'project.assets.json') -Raw | ConvertFrom-Json
function Copy-PackageNotice($PackageName, $FileName, $DestinationName) {
    $packageId = $assets.libraries.PSObject.Properties.Name |
        Where-Object { $_ -like "$PackageName/*" } | Select-Object -First 1
    foreach ($root in $assets.packageFolders.PSObject.Properties.Name) {
        $source = Join-Path (Join-Path $root $packageId.ToLowerInvariant()) $FileName
        if (Test-Path -LiteralPath $source -PathType Leaf) {
            Copy-Item -LiteralPath $source -Destination (Join-Path $notices $DestinationName)
            return
        }
    }
    throw "Missing dependency license for '$PackageName'."
}
Copy-PackageNotice 'NAudio' 'license.txt' 'NAudio.txt'
Copy-PackageNotice 'Newtonsoft.Json' 'LICENSE.md' 'Newtonsoft.Json.md'

foreach ($name in 'Desktop Frames', 'dfp', 'dfp-update') {
    $fileVersion = (Get-Item -LiteralPath (Join-Path $app "$name.exe")).VersionInfo.FileVersion
    if ($fileVersion -ne "$buildVersion") {
        throw "'$name' reports version $fileVersion. Expected $buildVersion."
    }
}
$cliVersion = & (Join-Path $app 'dfp.exe') --version
if ($LASTEXITCODE -ne 0 -or $cliVersion -notlike "*CLI $buildVersion *") { throw 'The packaged CLI and desktop versions must match.' }
New-Item -ItemType Directory -Path $package -Force | Out-Null
foreach ($item in (Get-ChildItem -LiteralPath $app | Where-Object Extension -NE '.pdb')) {
    Copy-Item -LiteralPath $item.FullName -Destination $package -Recurse
}
Write-Host "Desktop Frames+ $buildVersion is ready."
Write-Host "In Release Publisher, choose this desktop build folder:"
Write-Host $package
Write-Host "Build logs and symbols are in $work"
if ($ReportOutput) { Write-Output "DFP_RELEASE_FOLDER=$package" }

if ($OpenPublisher) {
    $publisherProject = Join-Path (Split-Path -Parent $PSScriptRoot) 'CleanUp and Backup\Release Publisher\Release Publisher.csproj'
    if (!(Test-Path -LiteralPath $publisherProject -PathType Leaf)) {
        throw "The desktop build is ready at '$package'. The local Release Publisher project was not found at '$publisherProject'."
    }
    $publisherOutput = Join-Path $work 'Release Publisher'
    Build-Project $publisherProject $publisherOutput (Join-Path $work 'Publisher-obj') 'Release Publisher' -KeepProjectVersion
    $launch = [Diagnostics.ProcessStartInfo]::new((Join-Path $publisherOutput 'Desktop Frames Release Publisher.exe'))
    $launch.ArgumentList.Add('--build-folder')
    $launch.ArgumentList.Add($package)
    [Diagnostics.Process]::Start($launch).Dispose()
}
