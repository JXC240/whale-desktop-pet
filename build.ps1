param([string]$OutputPath)

$ErrorActionPreference = 'Stop'
$sourceDir = Join-Path $PSScriptRoot 'src'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}

if (-not $OutputPath) {
    $OutputPath = Join-Path $PSScriptRoot '大肥鱼互动桌宠.exe'
}
$framework = Split-Path $compiler
$kitsRoot = (Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots' -ErrorAction SilentlyContinue).KitsRoot10
if (-not $kitsRoot) { $kitsRoot = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10' }
$winmd = Get-ChildItem -Path (Join-Path $kitsRoot 'UnionMetadata\*\Windows.winmd') -File |
    Where-Object { $_.Directory.Name -match '^10\.0\.\d+\.\d+$' -and [version]$_.Directory.Name -ge [version]'10.0.17763.0' } |
    Sort-Object { [version]$_.Directory.Name } -Descending | Select-Object -First 1
if (-not $winmd) { throw 'Building requires Windows SDK 10.0.17763 or later.' }
$arguments = @(
    '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/codepage:65001',
    '/reference:System.Drawing.dll', '/reference:System.Windows.Forms.dll',
    "/reference:$($winmd.FullName)", "/reference:$framework\System.Runtime.dll",
    "/reference:$framework\System.Runtime.WindowsRuntime.dll",
    "/out:$OutputPath",
    "/win32manifest:$sourceDir\app.manifest",
    "/win32icon:$sourceDir\Assets\Whale.ico",
    "/resource:$sourceDir\Assets\Whale.png,WhaleCompanion.Whale.png",
    "/resource:$sourceDir\Assets\Xiaozhi.png,WhaleCompanion.Xiaozhi.png",
    "/resource:$sourceDir\Assets\MotionFields.bin,WhaleCompanion.MotionFields.bin",
    "/resource:$sourceDir\Assets\Affection.png,WhaleCompanion.Affection.png",
    "/resource:$sourceDir\Assets\Games.png,WhaleCompanion.Games.png",
    "/resource:$sourceDir\Assets\TreasureIcons.png,WhaleCompanion.TreasureIcons.png",
    "/resource:$sourceDir\Assets\Xiqi.png,WhaleCompanion.Xiqi.png",
    "/resource:$sourceDir\Assets\XiqiCommonHD.png,WhaleCompanion.XiqiCommonHD.png",
    "/resource:$sourceDir\Assets\XiqiQipaoCommonHD.png,WhaleCompanion.XiqiQipaoCommonHD.png",
    "/resource:$sourceDir\Assets\XiqiCaptainCommonHD.png,WhaleCompanion.XiqiCaptainCommonHD.png",
    "/resource:$sourceDir\Assets\XiqiSecretaryCommonHD.png,WhaleCompanion.XiqiSecretaryCommonHD.png",
    "/resource:$sourceDir\Assets\XiqiLecturerCommonHD.png,WhaleCompanion.XiqiLecturerCommonHD.png",
    "/resource:$sourceDir\Assets\XiqiNurseCommonHD.png,WhaleCompanion.XiqiNurseCommonHD.png",
    "/resource:$sourceDir\Assets\XiqiResearcher.png,WhaleCompanion.XiqiResearcher.png",
    "/resource:$sourceDir\Assets\XiqiResearcherCommonHD.png,WhaleCompanion.XiqiResearcherCommonHD.png",
    "/resource:$sourceDir\Assets\XiqiMage.png,WhaleCompanion.XiqiMage.png",
    "/resource:$sourceDir\Assets\XiqiMageCommonHD.png,WhaleCompanion.XiqiMageCommonHD.png",
    "/resource:$sourceDir\Assets\XiqiDuelist.png,WhaleCompanion.XiqiDuelist.png",
    "/resource:$sourceDir\Assets\XiqiDuelistCommonHD.png,WhaleCompanion.XiqiDuelistCommonHD.png",
    "/resource:$sourceDir\Assets\XiqiFighter.png,WhaleCompanion.XiqiFighter.png",
    "/resource:$sourceDir\Assets\XiqiFighterCommonHD.png,WhaleCompanion.XiqiFighterCommonHD.png",
    "/resource:$sourceDir\Assets\XiqiResearchNote.png,WhaleCompanion.XiqiResearchNote.png",
    "/resource:$sourceDir\Assets\XiqiStarlight.png,WhaleCompanion.XiqiStarlight.png",
    "/resource:$sourceDir\Assets\XiqiVoltage.png,WhaleCompanion.XiqiVoltage.png",
    "/resource:$sourceDir\Assets\XiqiFinalRound.png,WhaleCompanion.XiqiFinalRound.png",
    "/resource:$sourceDir\Assets\XiqiSealedLetter.png,WhaleCompanion.XiqiSealedLetter.png",
    "/resource:$sourceDir\Assets\XiqiGlideHD.png,WhaleCompanion.XiqiGlideHD.png",
    "/resource:$sourceDir\Assets\XiqiScenesHD.png,WhaleCompanion.XiqiScenesHD.png",
    "/resource:$sourceDir\Assets\XiqiExtrasHD.png,WhaleCompanion.XiqiExtrasHD.png",
    "/resource:$sourceDir\Assets\XiqiQipao.png,WhaleCompanion.XiqiQipao.png",
    "/resource:$sourceDir\Assets\XiqiCaptain.png,WhaleCompanion.XiqiCaptain.png",
    "/resource:$sourceDir\Assets\XiqiSecretary.png,WhaleCompanion.XiqiSecretary.png",
    "/resource:$sourceDir\Assets\XiqiDesk.png,WhaleCompanion.XiqiDesk.png",
    "/resource:$sourceDir\Assets\XiqiLecturer.png,WhaleCompanion.XiqiLecturer.png",
    "/resource:$sourceDir\Assets\XiqiNurse.png,WhaleCompanion.XiqiNurse.png",
    "/resource:$sourceDir\Assets\XiqiChalk.png,WhaleCompanion.XiqiChalk.png",
    "/resource:$sourceDir\Assets\XiqiSecretaryBreak.png,WhaleCompanion.XiqiSecretaryBreak.png",
    "/resource:$sourceDir\Assets\XiqiQueenLook.png,WhaleCompanion.XiqiQueenLook.png",
    "/resource:$sourceDir\Assets\XiqiLeadDance.png,WhaleCompanion.XiqiLeadDance.png",
    "/resource:$sourceDir\Assets\XiqiFan.png,WhaleCompanion.XiqiFan.png",
    "/resource:$sourceDir\Assets\XiqiHelm.png,WhaleCompanion.XiqiHelm.png",
    "/resource:$sourceDir\Assets\XiqiAppointment.png,WhaleCompanion.XiqiAppointment.png",
    "/resource:$sourceDir\Assets\XiqiAfterClass.png,WhaleCompanion.XiqiAfterClass.png",
    "/resource:$sourceDir\Assets\XiqiAfterShift.png,WhaleCompanion.XiqiAfterShift.png",
    "/resource:$sourceDir\Assets\XiqiNurseBreak.png,WhaleCompanion.XiqiNurseBreak.png",
    "/resource:$sourceDir\Assets\XiqiGlideBridges.png,WhaleCompanion.XiqiGlideBridges.png",
    "/resource:$sourceDir\Assets\OutfitThumbnails.png,WhaleCompanion.OutfitThumbnails.png"
)
$sourceFiles = (Get-ChildItem -LiteralPath $sourceDir -Filter '*.cs' -File).FullName
& $compiler @arguments @sourceFiles
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
