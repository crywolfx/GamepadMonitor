[CmdletBinding()]
param([switch]$Test,[switch]$HardwareTest)
$ErrorActionPreference='Stop'
$here=(Resolve-Path -LiteralPath $PSScriptRoot).Path
$work=Join-Path $here 'work'
$out=Join-Path $here 'outputs'
foreach($path in @($work,$out)){
    if(!(Test-Path -LiteralPath $path)){New-Item -ItemType Directory -Path $path | Out-Null}
    if((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Use a regular build folder.'}
}
$compiler=Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$oldTemp=$env:TEMP
$oldTmp=$env:TMP
$env:TEMP=$env:TMP=$work
Push-Location -LiteralPath $here
try {
    $lib=Join-Path $work 'SDL3.dll'
    $zip=Join-Path $work 'SDL3-3.4.22-win32-x64.zip'
    if(!(Test-Path -LiteralPath $lib)){
        if(!(Test-Path -LiteralPath $zip)){
            Invoke-WebRequest -UseBasicParsing -Uri 'https://github.com/libsdl-org/SDL/releases/download/release-3.4.22/SDL3-3.4.22-win32-x64.zip' -OutFile $zip
        }
        if((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne '274a51d063f1e66dc4a529af80e52e5f9de382be3f045b84f0560d76b277f417'){throw 'SDL archive checksum mismatch'}
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $archive=[IO.Compression.ZipFile]::OpenRead($zip)
        try{[IO.Compression.ZipFileExtensions]::ExtractToFile($archive.GetEntry('SDL3.dll'),$lib)}finally{$archive.Dispose()}
    }
    if((Get-FileHash -LiteralPath $lib -Algorithm SHA256).Hash -ne '6CFFCF8ABEA2D0368AC7685E1E9BDF02A4F8D02BC33F623801F5898DE70C9AA1'){throw 'SDL3.dll checksum mismatch'}
    $client=Join-Path $work 'Orbit.ViGEmClient.dll'
    if(!(Test-Path $client)){
        $package=Join-Path $work 'vigem.zip'
        if(!(Test-Path $package)){
            Invoke-WebRequest -UseBasicParsing -Uri 'https://api.nuget.org/v3-flatcontainer/nefarius.vigem.client/1.21.256/nefarius.vigem.client.1.21.256.nupkg' -OutFile $package
        }
        if((Get-FileHash $package).Hash -ne 'FF460031B33E0882CD1166FE2D072D0FE97578480C61ED85DCCFA6C930FDB55E'){throw 'ViGEm package checksum mismatch'}
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $archive=[IO.Compression.ZipFile]::OpenRead($package)
        $buffer=New-Object IO.MemoryStream
        try{
            $archive.GetEntry('lib/netstandard2.0/Nefarius.ViGEm.Client.dll').Open().CopyTo($buffer)
            $stream=[Reflection.Assembly]::Load($buffer.ToArray()).GetManifestResourceStream('costura64.vigemclient.dll')
            $dest=[IO.File]::Create($client)
            try{$stream.CopyTo($dest)}finally{$dest.Dispose();$stream.Dispose()}
        }finally{$buffer.Dispose();$archive.Dispose()}
    }
    if((Get-FileHash $client).Hash -ne '00303F99E1968D523FBD08A7C691D60D145B7335059EC593947841D124C10875'){throw 'ViGEm client checksum mismatch'}
    $source='Updates.cs','PadMaps.cs','LocalEditor.cs','Art.cs','Shell.cs','History.cs','Frames.cs','Interactions.cs','QuickRepair.cs','DriverSource.cs','Controls52.cs','ControlPanel.cs','Maintenance.cs','DeviceControls.cs','Headset.cs','Inventory.cs','Overview.cs','OverviewModel.cs','OrbitArt.cs','DeskPage.cs','DeskPower.cs','MacroEditor.cs','Shortcuts.cs','Capture.cs','Device.cs','DevicesUI.cs','Diagram.cs','Editor.cs','EmbeddedSDL.cs','Layout.cs','Monitor.cs','Profiles.cs','SlotNames.cs','Universal.cs'
    $flags='/nologo','/r:System.Runtime.Serialization.dll',"/resource:$client,Orbit.ViGEmClient.dll",'/resource:ViGEmClient-LICENSE.txt,ViGEmClient-LICENSE.txt','/platform:x64','/optimize+','/win32manifest:app.manifest','/win32icon:app.ico',"/resource:$lib,SDL3.dll",'/resource:SDL3-LICENSE.txt,SDL3-LICENSE.txt'
    & $compiler @flags /target:winexe "/out:$out\Orbit.exe" @source
    if($LASTEXITCODE -ne 0){throw 'Build failed.'}
    Copy-Item -LiteralPath Manual.txt,SDL3-LICENSE.txt -Destination $out
    $suites=@()
    if($Test){$suites+='Checks','Verify','NamesTest','DeskTests','OrbitTests','ControlTests','HistoryTests','UpdateTests'}
    if($HardwareTest){$suites+='Field'}
    foreach($suite in $suites){
        $bin=Join-Path $work "$suite.exe"
        & $compiler @flags /target:exe /main:PadWatch.MonitorForm "/out:$bin" @source "$suite.cs"
        if($LASTEXITCODE -ne 0){throw "Test build failed ($suite)"}
        Push-Location -LiteralPath $work
        try{
            & $bin
            if($LASTEXITCODE -ne 0){throw "Test failed ($suite)"}
        }finally{Pop-Location}
    }
    Get-Item -LiteralPath "$out\Orbit.exe" | Select-Object FullName,Length
}finally{
    Pop-Location
    $env:TEMP=$oldTemp
    $env:TMP=$oldTmp
}
