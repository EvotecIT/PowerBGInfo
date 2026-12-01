$discoveryConfiguration = if ([string]::IsNullOrWhiteSpace($Env:PowerBGInfoDevelopmentConfiguration)) { 'Debug' } else { $Env:PowerBGInfoDevelopmentConfiguration }
$discoveryFallbackConfiguration = if ($discoveryConfiguration -eq 'Debug') { 'Release' } else { 'Debug' }
$discoveryFramework = if ($PSVersionTable.PSEdition -eq 'Desktop') { 'net472' } else { 'net10.0' }
$modulePath = $Env:POWERBGINFO_TEST_MODULE
if ([string]::IsNullOrWhiteSpace($modulePath)) {
    $modulePath = Join-Path -Path $PSScriptRoot -ChildPath "..\PowerBGInfo.PowerShell\bin\$discoveryConfiguration\$discoveryFramework\PowerBGInfo.PowerShell.dll"
    if (-not (Test-Path -LiteralPath $modulePath)) {
        $modulePath = Join-Path -Path $PSScriptRoot -ChildPath "..\PowerBGInfo.PowerShell\bin\$discoveryFallbackConfiguration\$discoveryFramework\PowerBGInfo.PowerShell.dll"
    }
}
Import-Module -Name $modulePath -Force

BeforeAll {
. (Join-Path $PSScriptRoot 'Get-TestModuleAssembly.ps1')
$testConfiguration = if ([string]::IsNullOrWhiteSpace($Env:PowerBGInfoDevelopmentConfiguration)) { 'Debug' } else { $Env:PowerBGInfoDevelopmentConfiguration }
$fallbackConfiguration = if ($testConfiguration -eq 'Debug') { 'Release' } else { 'Debug' }

function Get-BGInfoTestCliPath {
    if (-not [string]::IsNullOrWhiteSpace($Env:POWERBGINFO_TEST_CLI)) {
        return $Env:POWERBGINFO_TEST_CLI
    }

    $path = Join-Path -Path $PSScriptRoot -ChildPath "..\PowerBGInfo.Cli\bin\$testConfiguration\net8.0\PowerBGInfo.Cli.dll"
    if (-not (Test-Path -LiteralPath $path)) {
        $path = Join-Path -Path $PSScriptRoot -ChildPath "..\PowerBGInfo.Cli\bin\$fallbackConfiguration\net8.0\PowerBGInfo.Cli.dll"
    }
    return $path
}

function Invoke-BGInfoTestCli {
    param(
        [string] $Path,
        [Parameter(ValueFromRemainingArguments = $true)]
        [string[]] $Arguments
    )

    if ([IO.Path]::GetExtension($Path) -eq '.dll') {
        & dotnet $Path @Arguments
    } else {
        & $Path @Arguments
    }
    if ($LASTEXITCODE -ne 0) {
        throw "PowerBGInfo CLI exited with code $LASTEXITCODE."
    }
}

function Get-BGInfoTestPowerShellPath {
    $executable = if ($PSVersionTable.PSEdition -eq 'Desktop') {
        'powershell.exe'
    } elseif ([Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT) {
        'pwsh.exe'
    } else {
        'pwsh'
    }
    return Join-Path -Path $PSHOME -ChildPath $executable
}

function Read-TestRasterImage {
    param([string] $Path)

    $decoder = (Get-TestModuleAssembly -Name 'ChartForgeX').GetType('ChartForgeX.Raster.RasterImageDecoder', $true)
    return $decoder.GetMethod('Read', [type[]] @([string])).Invoke($null, [object[]] @($Path))
}

function Get-ImagePixelHash {
    param(
        [string] $Path
    )

    # Decode the image before hashing so encoder metadata cannot affect pixel equality.
    $image = Read-TestRasterImage -Path $Path
    $sha256 = [System.Security.Cryptography.SHA256]::Create()
    try {
        return ([System.BitConverter]::ToString($sha256.ComputeHash($image.Pixels))).Replace('-', '')
    } finally {
        $sha256.Dispose()
    }
}
}

Describe 'New-BGInfoValue cmdlet' {
    It 'creates entry' {
        $entry = New-BGInfoValue -Name 'Test' -Value 'X'
        $entry.Name | Should -Be 'Test'
        $entry.Value | Should -Be 'X'
    }

    It 'supports independent label and value font styles' {
        $entry = New-BGInfoValue -Name 'Test' -Value 'X' -FontWeight 800 -Italic -UnderlineStyle Double -StrikethroughStyle Dashed -Baseline Superscript -TextCase Uppercase -ValueFontWeight 300 -ValueItalic -ValueUnderlineStyle Wavy -ValueStrikethroughStyle Dotted -ValueBaseline Subscript -ValueTextCase ToggleCase

        $entry.FontWeight | Should -Be 800
        $entry.Italic | Should -BeTrue
        $entry.UnderlineStyle.ToString() | Should -Be 'Double'
        $entry.StrikethroughStyle.ToString() | Should -Be 'Dashed'
        $entry.Baseline.ToString() | Should -Be 'Superscript'
        $entry.TextCase.ToString() | Should -Be 'Uppercase'
        $entry.ValueFontWeight | Should -Be 300
        $entry.ValueItalic | Should -BeTrue
        $entry.ValueUnderlineStyle.ToString() | Should -Be 'Wavy'
        $entry.ValueStrikethroughStyle.ToString() | Should -Be 'Dotted'
        $entry.ValueBaseline.ToString() | Should -Be 'Subscript'
        $entry.ValueTextCase.ToString() | Should -Be 'ToggleCase'
        $entry.Bold | Should -BeNullOrEmpty
        $entry.Underline | Should -BeNullOrEmpty
        $entry.ValueBold | Should -BeNullOrEmpty
        $entry.ValueUnderline | Should -BeNullOrEmpty
    }

    It 'accepts intermediate numeric font weights and rejects out-of-range values' {
        (New-BGInfoValue -Name 'Test' -Value 'X' -FontWeight 550).FontWeight | Should -Be 550
        { New-BGInfoValue -Name 'Test' -Value 'X' -FontWeight 99 -ErrorAction Stop } | Should -Throw
        { New-BGInfoValue -Name 'Test' -Value 'X' -ValueFontWeight 901 -ErrorAction Stop } | Should -Throw
    }

    It 'defers builtin values to the renderer' {
        $entry = New-BGInfoValue -BuiltinValue 'HostName'
        $entry.Name | Should -Be 'HostName'
        $entry.Value | Should -BeNullOrEmpty
        $entry.BuiltinValue | Should -Be 'HostName'
    }

    It 'defers WMI-backed builtin values to the renderer' {
        $entry = New-BGInfoValue -BuiltinValue 'OSName'
        $entry.Name | Should -Be 'OSName'
        $entry.Value | Should -BeNullOrEmpty
        $entry.BuiltinValue | Should -Be 'OSName'
    }

    It 'creates template entries for foreach variables' {
        $entry = New-BGInfoValue -ForEach 'Volumes' -Name 'Drive {{DriveLetter}}' -Value '{{SizeRemaining}}'
        $entry.ForEach | Should -Be 'Volumes'
        $entry.Name | Should -Be 'Drive {{DriveLetter}}'
        $entry.Value | Should -Be '{{SizeRemaining}}'
        $entry.BuiltinValue | Should -BeNullOrEmpty
    }
}

Describe 'New-BGInfoLabel cmdlet' {
    It 'uses the explicit New-BGInfo color ahead of a theme ink default' {
        $config = New-BGInfo -Theme Aurora -Color Red -PassThru -ConfigurationDirectory $TestDrive {
            New-BGInfoLabel -Name 'Status'
        }

        $config.Color.ToHexRgba() | Should -Be '#FF0000FF'
        $config.Entries[0].Color | Should -BeNullOrEmpty
    }

    It 'supports native font styles' {
        $entry = New-BGInfoLabel -Name 'Test' -FontWeight 600 -Italic -UnderlineStyle Dotted -StrikethroughStyle Double -Baseline Subscript -TextCase SentenceCase

        $entry.Bold | Should -BeNullOrEmpty
        $entry.Underline | Should -BeNullOrEmpty
        $entry.FontWeight | Should -Be 600
        $entry.Italic | Should -BeTrue
        $entry.UnderlineStyle.ToString() | Should -Be 'Dotted'
        $entry.StrikethroughStyle.ToString() | Should -Be 'Double'
        $entry.Baseline.ToString() | Should -Be 'Subscript'
        $entry.TextCase.ToString() | Should -Be 'SentenceCase'
    }

    It 'accepts bare RGB hex color strings' {
        $entry = New-BGInfoLabel -Name 'Test' -Color 'ffffff'

        $entry.Color.A | Should -Be 255
        $entry.Color.R | Should -Be 255
        $entry.Color.G | Should -Be 255
        $entry.Color.B | Should -Be 255
    }

    It 'accepts ChartForgeX color tokens' {
        $entry = New-BGInfoLabel -Name 'Test' -Color 'Emerald400'

        $entry.Color.A | Should -Be 255
        $entry.Color.R | Should -Be 52
        $entry.Color.G | Should -Be 211
        $entry.Color.B | Should -Be 153
    }

    It 'accepts ChartForgeX named colors' {
        $entry = New-BGInfoLabel -Name 'Test' -Color 'White'

        $entry.Color.A | Should -Be 255
        $entry.Color.R | Should -Be 255
        $entry.Color.G | Should -Be 255
        $entry.Color.B | Should -Be 255
    }

    It 'rejects unknown color names' {
        { New-BGInfoLabel -Name 'Test' -Color 'definitely-not-a-color' -ErrorAction Stop } | Should -Throw
    }

    It 'rejects System.Drawing.Color values' {
        { New-BGInfoLabel -Name 'Test' -Color ([System.Drawing.Color]::White) -ErrorAction Stop } | Should -Throw
    }

    It 'rejects packed integer colors' {
        { New-BGInfoLabel -Name 'Test' -Color 0xFFFFFFFF -ErrorAction Stop } | Should -Throw
    }
}

Describe 'New-BGInfoVariable cmdlet' {
    It 'creates provider-backed variables' {
        $variable = New-BGInfoVariable -Name Volumes -Provider Volumes
        $variable.Name | Should -Be 'Volumes'
        $variable.Provider.ToString() | Should -Be 'Volumes'
    }
}

Describe 'New-BGInfo cmdlet parameters' {
    It 'creates topology groups with automatic bounds' {
        $group = New-BGInfoTopologyGroup -Id lab -Label Lab -Status Healthy

        $group.Width | Should -Be 0
        $group.Height | Should -Be 0
    }

    It 'supports UseScreenCoordinates' {
        $command = Get-Command New-BGInfo
        $command.Parameters.Keys | Should -Contain 'UseScreenCoordinates'
    }

    It 'supports ValueWrapWidth' {
        $command = Get-Command New-BGInfo
        $command.Parameters.Keys | Should -Contain 'ValueWrapWidth'
    }

    It 'supports label and value font style defaults' {
        $config = New-BGInfo {
            New-BGInfoValue -Name 'Test' -Value 'X'
        } -ConfigurationDirectory $TestDrive -Target File -FontWeight 900 -Italic -UnderlineStyle Double -StrikethroughStyle Dashed -Baseline Superscript -TextCase TitleCase -ValueFontWeight 200 -ValueItalic -ValueUnderlineStyle Wavy -ValueStrikethroughStyle Dotted -ValueBaseline Subscript -ValueTextCase Lowercase -PassThru

        $config.Bold | Should -BeTrue
        $config.Underline | Should -BeTrue
        $config.FontWeight | Should -Be 900
        $config.Italic | Should -BeTrue
        $config.UnderlineStyle.ToString() | Should -Be 'Double'
        $config.StrikethroughStyle.ToString() | Should -Be 'Dashed'
        $config.Baseline.ToString() | Should -Be 'Superscript'
        $config.TextCase.ToString() | Should -Be 'TitleCase'
        $config.ValueBold | Should -BeFalse
        $config.ValueUnderline | Should -BeTrue
        $config.ValueFontWeight | Should -Be 200
        $config.ValueItalic | Should -BeTrue
        $config.ValueUnderlineStyle.ToString() | Should -Be 'Wavy'
        $config.ValueStrikethroughStyle.ToString() | Should -Be 'Dotted'
        $config.ValueBaseline.ToString() | Should -Be 'Subscript'
        $config.ValueTextCase.ToString() | Should -Be 'Lowercase'
    }

    It 'supports chart title and value font styles' {
        $chart = New-BGInfoChart -Title 'CPU' -Value 42 -TitleColor Gold -ValueColor Cyan -TitleFontWeight 800 -TitleItalic -TitleUnderlineStyle Double -TitleStrikethroughStyle Dashed -TitleBaseline Superscript -TitleTextCase TitleCase -ValueFontWeight 300 -ValueItalic -ValueUnderlineStyle Wavy -ValueStrikethroughStyle Dotted -ValueBaseline Subscript -ValueTextCase ToggleCase

        $chart.TitleBold | Should -BeNullOrEmpty
        $chart.TitleUnderline | Should -BeNullOrEmpty
        $chart.TitleColor | Should -Not -BeNullOrEmpty
        $chart.ValueColor | Should -Not -BeNullOrEmpty
        $chart.TitleFontWeight | Should -Be 800
        $chart.TitleItalic | Should -BeTrue
        $chart.TitleUnderlineStyle.ToString() | Should -Be 'Double'
        $chart.TitleStrikethroughStyle.ToString() | Should -Be 'Dashed'
        $chart.TitleBaseline.ToString() | Should -Be 'Superscript'
        $chart.TitleTextCase.ToString() | Should -Be 'TitleCase'
        $chart.ValueBold | Should -BeNullOrEmpty
        $chart.ValueUnderline | Should -BeNullOrEmpty
        $chart.ValueFontWeight | Should -Be 300
        $chart.ValueItalic | Should -BeTrue
        $chart.ValueUnderlineStyle.ToString() | Should -Be 'Wavy'
        $chart.ValueStrikethroughStyle.ToString() | Should -Be 'Dotted'
        $chart.ValueBaseline.ToString() | Should -Be 'Subscript'
        $chart.ValueTextCase.ToString() | Should -Be 'ToggleCase'
    }

    It 'supports JsonPath export' {
        $command = Get-Command New-BGInfo
        $command.Parameters.Keys | Should -Contain 'JsonPath'
        $command.Parameters.Keys | Should -Contain 'ExportOnly'
        $command.Parameters.Keys | Should -Contain 'PassThru'
    }

    It 'supports chart stack options' {
        $command = Get-Command New-BGInfo
        $command.Parameters.Keys | Should -Contain 'ChartLayout'
        $command.Parameters.Keys | Should -Contain 'ChartStackAlignToTextBlock'
        $command.Parameters.Keys | Should -Contain 'ChartStackOutsideTextBlock'
    }

    It 'supports disabling wallpaper slideshow preservation' {
        $command = Get-Command New-BGInfo
        $command.Parameters.Keys | Should -Contain 'DisableWallpaperSlideshow'
    }

    It 'supports recipe variables through inline content' {
        $command = Get-Command New-BGInfoVariable
        $command.Parameters.Keys | Should -Contain 'Provider'
    }

    It 'exports visual canvas helper cmdlets' {
        Get-Command New-BGInfoVisualCanvas | Should -Not -BeNullOrEmpty
        Get-Command New-BGInfoVisualCanvasTile | Should -Not -BeNullOrEmpty
        Get-Command New-BGInfoVisualCanvasFeature | Should -Not -BeNullOrEmpty
        Get-Command New-BGInfoImage | Should -Not -BeNullOrEmpty
    }

    It 'supports visual canvas theme parameters' {
        $command = Get-Command New-BGInfoVisualCanvas
        $command.Parameters.Keys | Should -Contain 'TitleColor'
        $command.Parameters.Keys | Should -Contain 'TileValueColor'
        $command.Parameters.Keys | Should -Contain 'HeroBadgeTextColor'
        $command.Parameters.Keys | Should -Contain 'NoHeroBadge'
        $command.Parameters.Keys | Should -Contain 'NoHeroContent'
        $command.Parameters.Keys | Should -Contain 'HeroBadgeText'
        $command.Parameters.Keys | Should -Contain 'HeroBadgeImagePath'
        $command.Parameters.Keys | Should -Contain 'HeroBadgeImageFit'
        $command.Parameters.Keys | Should -Contain 'LayoutPreset'
        $command.Parameters.Keys | Should -Contain 'TileWidth'
        $command.Parameters.Keys | Should -Contain 'TileHeight'
        $command.Parameters.Keys | Should -Contain 'TileGap'
        $command.Parameters.Keys | Should -Contain 'LeftTileWidth'
        $command.Parameters.Keys | Should -Contain 'RightTileWidth'
        $command.Parameters.Keys | Should -Contain 'CenterTileWidth'
        $command.Parameters.Keys | Should -Contain 'CenterTileOffsetX'
        $command.Parameters.Keys | Should -Contain 'CenterTileOffsetY'
        $command.Parameters.Keys | Should -Contain 'TileTextFitPolicy'
        $tileCommand = Get-Command New-BGInfoVisualCanvasTile
        $tileCommand.Parameters.Keys | Should -Contain 'MiniChartKind'
        $tileCommand.Parameters.Keys | Should -Contain 'Width'
        $tileCommand.Parameters.Keys | Should -Contain 'Height'
        $tileCommand.Parameters.Keys | Should -Contain 'TextFitPolicy'
        $tileCommand.Parameters['Side'].Aliases | Should -Contain 'Lane'
        $tileCommand.Parameters.Keys | Should -Contain 'TextScale'
        $tileCommand.Parameters.Keys | Should -Contain 'LabelFontSize'
        $tileCommand.Parameters.Keys | Should -Contain 'ValueFontSize'
        $tileCommand.Parameters.Keys | Should -Contain 'DetailFontSize'
    }
}

Describe 'New-BGInfoVisualCanvas cmdlets' {
    It 'exports shared theme modes without freezing inherited styles and preserves explicit overrides' {
        $chart = New-BGInfoChart -Title CPU -Value 42 -ThemeMode Dark
        $visual = New-BGInfoVisualCanvas -ThemeMode Light -NoHeroContent
        $path = Join-Path $TestDrive 'shared-theme.json'
        New-BGInfo { $chart; $visual } -Target File -ConfigurationDirectory $TestDrive -JsonPath $path -ExportOnly | Should -Be $path
        $json = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json

        $json.Charts[0].ThemeMode | Should -Be 'Dark'
        $json.VisualCanvases[0].ThemeMode | Should -Be 'Light'
        # .NET Framework writes null fields; newer .NET omits them. Both mean inherited.
        $json.FontFamilyName | Should -BeNullOrEmpty
        $json.ValueFontFamilyName | Should -BeNullOrEmpty
        $json.VisualCanvases[0].Accent | Should -BeNullOrEmpty
        $visual.ThemeMode = 'Dark'
        $expected = [ChartForgeX.Themes.VisualDesignTokens]::GraphiteDark()
        $visual.Accent.ToHexRgba() | Should -Be $expected.Accent.ToHexRgba()

        $custom = New-BGInfoVisualCanvas -ThemeMode Light -Accent Cyan -TileValueColor Gold
        $custom.ThemeMode = 'Dark'
        $custom.Accent.ToHexRgba() | Should -Be '#00FFFFFF'
        $custom.TileValueColor.ToHexRgba() | Should -Be '#FFD700FF'
        $customPath = Join-Path $TestDrive 'custom-theme.json'
        New-BGInfo { $custom } -FontFamilyName Calibri -ValueFontFamilyName Consolas -Target File -ConfigurationDirectory $TestDrive -JsonPath $customPath -ExportOnly | Out-Null
        $customJson = Get-Content -LiteralPath $customPath -Raw | ConvertFrom-Json
        $customJson.VisualCanvases[0].Accent | Should -Be '#00FFFFFF'
        $customJson.VisualCanvases[0].TileValueColor | Should -Be '#FFD700FF'
        $customJson.FontFamilyName | Should -Be 'Calibri'
        $customJson.ValueFontFamilyName | Should -Be 'Consolas'

        # Exercise the public JSON loader and native renderer with a small file-only fixture.
        $sourcePath = Join-Path $TestDrive 'font-source.png'
        New-BGInfo -Target File -ConfigurationDirectory $TestDrive -OutputFileName 'font-source.png' {
            New-BGInfoBackground -Width 360 -Height 200 -Color Navy
        } | Out-Null
        $fontChart = New-BGInfoChart -Title 'Memory working set' -Kind Bar -Values 42,65 -ThemeMode Dark -NoHistory -ShowDataLabels -Width 320 -Height 180 -Anchor TopLeft -OffsetX 20 -OffsetY 10
        $inheritedPath = Join-Path $TestDrive 'inherited-font.json'
        New-BGInfo { $fontChart } -FilePath $sourcePath -Target File -ConfigurationDirectory $TestDrive -OutputFileName 'inherited-font.png' -JsonPath $inheritedPath -ExportOnly | Out-Null
        $inheritedOutput = Invoke-BGInfo -Path $inheritedPath -NoApply
        $fontChart.FontFamilyName = ([ChartForgeX.Themes.VisualTheme]::Graphite()).Typography.Family
        $canonicalPath = Join-Path $TestDrive 'canonical-font.json'
        New-BGInfo { $fontChart } -FilePath $sourcePath -Target File -ConfigurationDirectory $TestDrive -OutputFileName 'canonical-font.png' -JsonPath $canonicalPath -ExportOnly | Out-Null
        $canonicalOutput = Invoke-BGInfo -Path $canonicalPath -NoApply
        Get-ImagePixelHash -Path $inheritedOutput | Should -Be (Get-ImagePixelHash -Path $canonicalOutput)
    }

    It 'creates a visual canvas model' {
        $tile = New-BGInfoVisualCanvasTile -Lane Center -Icon PC `
            -Label HOSTNAME -Value '{{HostName}}' -Detail '{{OSName}}' `
            -Width 460 -Height 144 -Progress 0.25 -SurfaceStyle Raised `
            -IconKind Computer -MiniChartKind Sparkline `
            -TextFitPolicy SingleLineEllipsis -MiniChartValues 18,26,22 `
            -MiniChartMaximum 100 -TextScale 1.5 -LabelFontSize 17 `
            -ValueFontSize 26 -DetailFontSize 14
        $feature = New-BGInfoVisualCanvasFeature -Icon PS -Label 'LIGHTWEIGHT'

        $path = Join-Path -Path $TestDrive -ChildPath 'logo.png'
        Set-Content -LiteralPath $path -Value 'not-a-real-rendered-image'

        $visual = New-BGInfoVisualCanvas -Title PowerBGInfo `
            -Subtitle 'Desktop insights' -Width 1200 -Height 630 `
            -TitleColor White -TileValueColor '#F8FAFC' `
            -HeroBadgeTextColor AliceBlue -HeroBadgeText EV `
            -HeroBadgeImagePath $path -HeroBadgeImageFit Cover `
            -HeroBadgeImagePadding 14 -HeroBadgeImageOpacity 0.82 `
            -NoHeroContent -FeatureAnchor BottomRight -FeatureWidth 610 `
            -FeatureOffsetX 165 -FeatureOffsetY 120 -LayoutPreset WideRails `
            -TileWidth 420 -TileHeight 132 -TileGap 24 `
            -LeftTileWidth 430 -RightTileWidth 460 -CenterTileWidth 440 `
            -LeftTileOffsetX 8 -LeftTileOffsetY 10 -RightTileOffsetX 12 `
            -RightTileOffsetY 14 -CenterTileOffsetX -18 `
            -CenterTileOffsetY 16 -TileTextFitPolicy WrapThenShrink `
            -TileTextScale 1.4 -Tile $tile -Feature $feature

        $visual.GetType().FullName | Should -Be 'PowerBGInfo.BgInfoVisualCanvas'
        $visual.Title | Should -Be 'PowerBGInfo'
        $visual.LayoutPreset.ToString() | Should -Be 'WideRails'
        $visual.TitleColor | Should -Not -BeNullOrEmpty
        $visual.TileValueColor | Should -Not -BeNullOrEmpty
        $visual.HeroBadgeTextColor | Should -Not -BeNullOrEmpty
        $visual.HeroBadgeVisible | Should -BeTrue
        $visual.HeroContentVisible | Should -BeFalse
        $visual.HeroBadgeText | Should -Be 'EV'
        $visual.HeroBadgeImagePath | Should -Be (Resolve-Path -LiteralPath $path).Path
        $visual.HeroBadgeImageFit.ToString() | Should -Be 'Cover'
        $visual.HeroBadgeImagePadding | Should -Be 14
        $visual.HeroBadgeImageOpacity | Should -Be 0.82
        $visual.FeatureAnchor.ToString() | Should -Be 'BottomRight'
        $visual.FeatureWidth | Should -Be 610
        $visual.FeatureOffsetX | Should -Be 165
        $visual.FeatureOffsetY | Should -Be 120
        $visual.TileWidth | Should -Be 420
        $visual.TileHeight | Should -Be 132
        $visual.TileGap | Should -Be 24
        $visual.LeftTileWidth | Should -Be 430
        $visual.RightTileWidth | Should -Be 460
        $visual.CenterTileWidth | Should -Be 440
        $visual.LeftTileOffsetX | Should -Be 8
        $visual.LeftTileOffsetY | Should -Be 10
        $visual.RightTileOffsetX | Should -Be 12
        $visual.RightTileOffsetY | Should -Be 14
        $visual.CenterTileOffsetX | Should -Be -18
        $visual.CenterTileOffsetY | Should -Be 16
        $visual.TileTextFitPolicy.ToString() | Should -Be 'WrapThenShrink'
        $visual.TileTextScale | Should -Be 1.4
        $visual.Tiles.Count | Should -Be 1
        $visual.Tiles[0].Value | Should -Be '{{HostName}}'
        $visual.Tiles[0].Width | Should -Be 460
        $visual.Tiles[0].Height | Should -Be 144
        $visual.Tiles[0].SurfaceStyle.ToString() | Should -Be 'Raised'
        $visual.Tiles[0].IconKind.ToString() | Should -Be 'Computer'
        $visual.Tiles[0].MiniChartKind.ToString() | Should -Be 'Sparkline'
        $visual.Tiles[0].TextFitPolicy.ToString() | Should -Be 'SingleLineEllipsis'
        $visual.Tiles[0].TextScale | Should -Be 1.5
        $visual.Tiles[0].LabelFontSize | Should -Be 17
        $visual.Tiles[0].ValueFontSize | Should -Be 26
        $visual.Tiles[0].DetailFontSize | Should -Be 14
        $visual.Tiles[0].MiniChartValues.Count | Should -Be 3
        $visual.Tiles[0].MiniChartMaximum | Should -Be 100
        $visual.Tiles[0].Side.ToString() | Should -Be 'Center'
        $visual.Features.Count | Should -Be 1
    }

    It 'uses theme scale as the canvas default and keeps explicit scales' {
        $theme = New-BGInfoTheme Graphite -Mode Dark -Scale 1.5
        $defaultTile = New-BGInfoVisualCanvasTile -Label HOST -Value WK01
        $themePath = Join-Path $TestDrive 'theme-tile-scale.json'
        New-BGInfo {
                New-BGInfoVisualCanvas -Tile $defaultTile
            } -Theme $theme -Target File -ConfigurationDirectory $TestDrive `
            -OutputFileName 'theme-tile-scale.png' -JsonPath $themePath `
            -ExportOnly | Out-Null
        $themeJson = Get-Content -LiteralPath $themePath -Raw | ConvertFrom-Json
        $themeJson.VisualCanvases[0].TileTextScale | Should -Be 1.5

        $baselineTheme = New-BGInfoTheme Graphite -Mode Dark -Scale 1
        $renderTile = New-BGInfoVisualCanvasTile -Icon PC `
            -IconKind Computer -Label HOST -Value WK01
        New-BGInfo {
                New-BGInfoVisualCanvas -Tile $renderTile
            } -Theme $baselineTheme -Target File -ConfigurationDirectory $TestDrive `
            -OutputFileName 'theme-tile-scale-default.png' | Out-Null
        New-BGInfo {
                New-BGInfoVisualCanvas -Tile $renderTile
            } -Theme $theme -Target File -ConfigurationDirectory $TestDrive `
            -OutputFileName 'theme-tile-scale-large.png' | Out-Null
        $baselineRender = Join-Path $TestDrive 'theme-tile-scale-default.png'
        $scaledRender = Join-Path $TestDrive 'theme-tile-scale-large.png'
        (Get-ImagePixelHash -Path $scaledRender) | Should -Not -Be `
            (Get-ImagePixelHash -Path $baselineRender)

        $explicitTile = New-BGInfoVisualCanvasTile -Label HOST -Value WK01 `
            -TextScale 1.75
        $explicitPath = Join-Path $TestDrive 'explicit-tile-scale.json'
        New-BGInfo {
                New-BGInfoVisualCanvas -TileTextScale 1.25 -Tile $explicitTile
            } -Theme $theme -Target File -ConfigurationDirectory $TestDrive `
            -OutputFileName 'explicit-tile-scale.png' -JsonPath $explicitPath `
            -ExportOnly | Out-Null
        $explicitJson = Get-Content -LiteralPath $explicitPath -Raw | ConvertFrom-Json
        $explicitJson.VisualCanvases[0].TileTextScale | Should -Be 1.25
        $explicitJson.VisualCanvases[0].Tiles[0].TextScale | Should -Be 1.75
    }

    It 'keeps template feature placement when only the strip size changes' {
        $visual = New-BGInfoVisualCanvas -Title PowerBGInfo -FeatureWidth 610 -FeatureHeight 52

        $visual.FeatureAnchor | Should -BeNullOrEmpty
        $visual.FeatureWidth | Should -Be 610
        $visual.FeatureHeight | Should -Be 52
    }

    It 'can disable the hero badge' {
        $visual = New-BGInfoVisualCanvas -Title PowerBGInfo -NoHeroBadge

        $visual.HeroBadgeVisible | Should -BeFalse
    }

    It 'keeps themed hero text when only the badge is disabled' {
        $theme = New-BGInfoTheme -Preset Corporate -Mode Dark
        $config = New-BGInfo -Theme $theme -PassThru -ConfigurationDirectory $TestDrive {
            New-BGInfoVisualCanvas -Title PowerBGInfo -Subtitle 'Desktop insights' -NoHeroBadge
        }

        $config.VisualCanvases[0].HeroContentVisible | Should -BeTrue
        $config.VisualCanvases[0].HeroBadgeVisible | Should -BeFalse
    }

    It 'can disable all hero content' {
        $visual = New-BGInfoVisualCanvas -NoHeroContent

        $visual.HeroContentVisible | Should -BeFalse
        $visual.HeroBadgeVisible | Should -BeTrue
    }

    It 'warns when centered tiles may overlap visible hero content' {
        $tile = New-BGInfoVisualCanvasTile -Lane Center -Label HOSTNAME -Value '{{HostName}}'
        $layoutWarnings = @()

        $null = New-BGInfoVisualCanvas -Tile $tile -WarningAction SilentlyContinue -WarningVariable layoutWarnings

        $layoutWarnings | Should -Match 'NoHeroContent'
    }
}

Describe 'New-BGInfoImage cmdlet' {
    It 'creates an image overlay model' {
        $path = Join-Path -Path $TestDrive -ChildPath 'logo.png'
        Set-Content -LiteralPath $path -Value 'not-a-real-rendered-image'

        $image = New-BGInfoImage -Path $path -Width 180 -Anchor BottomRight -OffsetX 72 -OffsetY 54 -Opacity 0.85 -Fit Contain

        $image.GetType().FullName | Should -Be 'PowerBGInfo.BgInfoImage'
        $image.Path | Should -Be (Resolve-Path -LiteralPath $path).Path
        $image.Width | Should -Be 180
        $image.Anchor.ToString() | Should -Be 'BottomRight'
        $image.OffsetX | Should -Be 72
        $image.OffsetY | Should -Be 54
        $image.Opacity | Should -Be 0.85
        $image.Fit.ToString() | Should -Be 'Contain'
    }

    It 'rejects non-finite opacity' {
        $path = Join-Path -Path $TestDrive -ChildPath 'logo.png'
        Set-Content -LiteralPath $path -Value 'not-a-real-rendered-image'

        { New-BGInfoImage -Path $path -Opacity ([double]::NaN) } | Should -Throw
        { New-BGInfoImage -Path $path -Opacity ([double]::PositiveInfinity) } | Should -Throw
    }

    It 'honors single-axis absolute positions' {
        $path = Join-Path -Path $TestDrive -ChildPath 'logo.png'
        Set-Content -LiteralPath $path -Value 'not-a-real-rendered-image'

        $xOnly = New-BGInfoImage -Path $path -PositionX 123
        $yOnly = New-BGInfoImage -Path $path -PositionY 456

        $xOnly.PositionX | Should -Be 123
        $xOnly.PositionY | Should -BeNullOrEmpty
        $yOnly.PositionX | Should -BeNullOrEmpty
        $yOnly.PositionY | Should -Be 456
    }
}

Describe 'Export-BGInfoConfiguration cmdlet' {
    It 'writes json configuration file' {
        $config = New-BGInfoConfiguration -Target File
        $path = Join-Path -Path $TestDrive -ChildPath 'bginfo.json'
        Export-BGInfoConfiguration -InputObject $config -Path $path -Force -PassThru | Should -Be $path
        Test-Path -LiteralPath $path | Should -BeTrue
        (Get-Content -LiteralPath $path -Raw).Length | Should -BeGreaterThan 0
    }

    It 'preserves builtin values in exported json' {
        $config = New-BGInfoConfiguration -Target File
        $config.Entries.Add((New-BGInfoValue -BuiltinValue HostName))
        $path = Join-Path -Path $TestDrive -ChildPath 'builtin.json'

        Export-BGInfoConfiguration -InputObject $config -Path $path -Force | Out-Null

        $json = Get-Content -LiteralPath $path -Raw
        $json | Should -Match '"BuiltinValue"\s*:\s*"HostName"'
        $json | Should -Not -Match '"Value"\s*:\s*"'
    }

    It 'supports multiple pipeline inputs' {
        $config1 = New-BGInfoConfiguration -Target File
        $config2 = New-BGInfoConfiguration -Target File
        $path = Join-Path -Path $TestDrive -ChildPath 'pipeline.json'

        $result = @((@($config1, $config2) | Export-BGInfoConfiguration -Path $path -Force -PassThru))

        $result.Count | Should -Be 2
        $result | Should -Be @($path, $path)
    }
}

Describe 'New-BGInfoConfiguration cmdlet' {
    It 'creates configuration with overrides' {
        $config = New-BGInfoConfiguration -Target File -MonitorIndex 1 -SpaceX 5 -SpaceY 7 -ValueWrapWidth 240 -Bold -Underline -ValueBold -ValueUnderline -ChartLayout Stack -ChartStackAlignToTextBlock -ChartStackOutsideTextBlock -DisableWallpaperSlideshow
        $config.Target.ToString() | Should -Be 'File'
        $config.MonitorIndex | Should -Be 1
        $config.SpaceX | Should -Be 5
        $config.SpaceY | Should -Be 7
        $config.ValueWrapWidth | Should -Be 240
        $config.Bold | Should -BeTrue
        $config.Underline | Should -BeTrue
        $config.ValueBold | Should -BeTrue
        $config.ValueUnderline | Should -BeTrue
        $config.ChartLayout.ToString() | Should -Be 'Stack'
        $config.ChartStackAlignToTextBlock | Should -BeTrue
        $config.ChartStackOutsideTextBlock | Should -BeTrue
        $config.PreserveWallpaperSlideshow | Should -BeFalse
    }

    It 'accepts visual canvas overlays directly' {
        $visual = New-BGInfoVisualCanvas -Title PowerBGInfo

        $config = New-BGInfoConfiguration -Target File -VisualCanvas $visual

        $config.VisualCanvases.Count | Should -Be 1
        $config.VisualCanvases[0].Title | Should -Be 'PowerBGInfo'
    }
}

Describe 'Invoke-BGInfo cmdlet' {
    It 'generates output from json without applying wallpaper' {
        $sampleImage = Join-Path -Path $PSScriptRoot -ChildPath '..\..\Examples\Samples\TapC-Evotec-2560x1080.jpg'
        $sampleImage = (Resolve-Path -Path $sampleImage).Path
        $outputDir = Join-Path -Path $TestDrive -ChildPath 'bginfo'
        $configPath = Join-Path -Path $TestDrive -ChildPath 'bginfo.json'
        $config = [ordered]@{
            ConfigurationDirectory = $outputDir
            FilePath               = $sampleImage
            Target                 = 'File'
            Entries                = @(
                [ordered]@{
                    Type         = 'Value'
                    Name         = 'Host'
                    BuiltinValue = 'HostName'
                }
            )
        }
        $config | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $configPath -Encoding UTF8

        $result = Invoke-BGInfo -Path $configPath -NoApply
        Test-Path -LiteralPath $result | Should -BeTrue
    }
}

Describe 'New-BGInfo json export' {
    It 'exports json from inline authoring without rendering' {
        $path = Join-Path -Path $TestDrive -ChildPath 'inline.json'

        $result = New-BGInfo {
            New-BGInfoValue -BuiltinValue HostName
            New-BGInfoChart -Id 'cpu' -Title 'CPU' -Metric CpuPercent -ValueSuffix '%' -Kind Sparkline
        } -ConfigurationDirectory $TestDrive -Target Both -JsonPath $path -ExportOnly

        $result | Should -Be $path
        Test-Path -LiteralPath $path | Should -BeTrue
        $json = Get-Content -LiteralPath $path -Raw
        $json | Should -Match '"BuiltinValue"\s*:\s*"HostName"'
        $json | Should -Match '"Metric"\s*:\s*"CpuPercent"'
        $json | Should -Match '"Target"\s*:\s*"Both"'
    }

    It 'exports visual canvases from inline authoring' {
        $path = Join-Path -Path $TestDrive -ChildPath 'visual-canvas.json'
        $tile = New-BGInfoVisualCanvasTile -Side Left -Icon PC -Label HOSTNAME -Value '{{HostName}}'

        New-BGInfo {
            New-BGInfoVisualCanvas -Title PowerBGInfo -Subtitle 'Desktop insights' -Tile $tile
        } -ConfigurationDirectory $TestDrive -Target File -JsonPath $path -ExportOnly | Out-Null

        $json = Get-Content -LiteralPath $path -Raw
        $json | Should -Match '"VisualCanvases"'
        $json | Should -Match '"Value"\s*:\s*"\{\{HostName\}\}"'
    }
}

Describe 'New-BGInfo passthru' {
    It 'returns configuration objects for script-backed runners' {
        $config = New-BGInfo {
            New-BGInfoValue -BuiltinValue HostName
        } -ConfigurationDirectory $TestDrive -Target File -PassThru

        $config.GetType().FullName | Should -Be 'PowerBGInfo.BgInfoConfiguration'
        $config.Target.ToString() | Should -Be 'File'
        $config.Entries.Count | Should -Be 1
        $config.Entries[0].BuiltinValue | Should -Be 'HostName'
    }
}

Describe 'Generated backgrounds and shared panels' {
    It 'collects a generated background from the New-BGInfo script block' {
        $config = New-BGInfo {
            New-BGInfoBackground -Width 1280 -Height 720 -Color '#05070F' `
                -Gradient '#0B1022', '#05070F' -GradientAngle 90 `
                -Pattern Dots -PatternSpacing 40 -Glow @(
                    New-BGInfoBackgroundGlow -X 0.2 -Y 0.1 -Radius 0.5 -Color '#4F46E566'
                )
        } -ConfigurationDirectory $TestDrive -Target File -PassThru

        $background = $config.Background
        $background.Width | Should -Be 1280
        $background.Height | Should -Be 720
        $background.GradientStart.ToHexRgba() | Should -Be '#0B1022FF'
        $background.GradientAngle | Should -Be 90
        $background.Pattern.ToString() | Should -Be 'Dots'
        $background.Glows.Count | Should -Be 1
        $background.Glows[0].Color.ToHexRgba() | Should -Be '#4F46E566'
    }

    It 'renders a generated background to a file without a wallpaper image' {
        $path = New-BGInfo {
            New-BGInfoBackground -Width 320 -Height 200 -Gradient '#102030', '#203040'
            New-BGInfoLabel -Name 'HOST-01' -Color White -FontSize 32
        } -ConfigurationDirectory $TestDrive -OutputFileName 'generated.png' -Target File

        Test-Path -LiteralPath $path | Should -BeTrue
        $image = Read-TestRasterImage -Path $path
        $image.Width | Should -Be 320
        $image.Height | Should -Be 200
    }

    It 'rejects a gradient with other than two colors' {
        { New-BGInfoBackground -Gradient '#000000' } | Should -Throw
    }

    It 'adds panel corners and borders to charts and topologies' {
        $chart = New-BGInfoChart -Title 'CPU' -Values 1, 2 -CornerRadius 18 -BorderColor '#FFFFFF1F'
        $chart.CornerRadius | Should -Be 18
        $chart.BorderColor.ToHexRgba() | Should -Be '#FFFFFF1F'

        $topology = New-BGInfoTopology -Title 'Path' -ThemeMode Light -Scale 2 `
            -BackgroundColor '#FFFFFFC7' -BorderColor '#0F172A1A' -CornerRadius 18 `
            -TitleFontSize 15 -TitleTextCase Uppercase -TopologyDefinition {
                New-BGInfoTopologyNode -Id 'a' -Label 'A'
            }
        $topology.Theme | Should -Be 'Light'
        $topology.Scale | Should -Be 2
        $topology.HasPanel | Should -BeTrue
        $topology.TitleTextCase.ToString() | Should -Be 'Uppercase'
    }

    It 'accepts a background in New-BGInfoConfiguration' {
        $background = New-BGInfoBackground -Color '#101010'
        $config = New-BGInfoConfiguration -Target File -Background $background
        $config.Background.Color.ToHexRgba() | Should -Be '#101010FF'
    }
}

Describe 'CLI interoperability' {
    It 'renders the same image from PowerShell-exported json' {
        $sampleImage = Join-Path -Path $PSScriptRoot -ChildPath '..\..\Examples\Samples\TapC-Evotec-2560x1080.jpg'
        $sampleImage = (Resolve-Path -Path $sampleImage).Path
        $outputDir = Join-Path -Path $TestDrive -ChildPath 'interop'
        $configPath = Join-Path -Path $TestDrive -ChildPath 'interop.json'
        $cliPath = Get-BGInfoTestCliPath

        $config = New-BGInfoConfiguration -Target File
        $config.FilePath = $sampleImage
        $config.ConfigurationDirectory = $outputDir
        $config.OutputFileName = 'powershell.png'
        $config.Entries.Add((New-BGInfoValue -BuiltinValue HostName))
        Export-BGInfoConfiguration -InputObject $config -Path $configPath -Force | Out-Null

        $psResult = Invoke-BGInfo -Path $configPath -NoApply
        Invoke-BGInfoTestCli $cliPath --config $configPath --output cli.png --no-apply | Out-Null
        $cliResult = Join-Path -Path $outputDir -ChildPath 'cli.png'

        Get-ImagePixelHash -Path $psResult | Should -Be (Get-ImagePixelHash -Path $cliResult)
    }

    It 'renders from json exported by inline New-BGInfo authoring' {
        $sampleImage = Join-Path -Path $PSScriptRoot -ChildPath '..\..\Examples\Samples\TapC-Evotec-2560x1080.jpg'
        $sampleImage = (Resolve-Path -Path $sampleImage).Path
        $outputDir = Join-Path -Path $TestDrive -ChildPath 'inline-cli'
        $configPath = Join-Path -Path $TestDrive -ChildPath 'inline-cli.json'
        $cliPath = Get-BGInfoTestCliPath

        New-BGInfo {
            New-BGInfoValue -BuiltinValue HostName
        } -FilePath $sampleImage -ConfigurationDirectory $outputDir -Target File -OutputFileName 'inline.png' -JsonPath $configPath -ExportOnly | Out-Null

        Invoke-BGInfoTestCli $cliPath --config $configPath --no-apply | Out-Null
        Test-Path -LiteralPath (Join-Path -Path $outputDir -ChildPath 'inline.png') | Should -BeTrue
    }

    It 'renders provider-backed foreach entries through the CLI' {
        $sampleImage = Join-Path -Path $PSScriptRoot -ChildPath '..\..\Examples\Samples\TapC-Evotec-2560x1080.jpg'
        $sampleImage = (Resolve-Path -Path $sampleImage).Path
        $outputDir = Join-Path -Path $TestDrive -ChildPath 'volume-cli'
        $configPath = Join-Path -Path $TestDrive -ChildPath 'volume-cli.json'
        $cliPath = Get-BGInfoTestCliPath

        New-BGInfo {
            New-BGInfoVariable -Name Volumes -Provider Volumes
            New-BGInfoValue -ForEach Volumes -Name 'Drive {{DriveLetter}}' -Value '{{SizeRemaining}}'
        } -FilePath $sampleImage -ConfigurationDirectory $outputDir -Target File -OutputFileName 'volumes.png' -JsonPath $configPath -ExportOnly | Out-Null

        $json = Get-Content -LiteralPath $configPath -Raw
        $json | Should -Match '"Provider"\s*:\s*"Volumes"'
        $json | Should -Match '"ForEach"\s*:\s*"Volumes"'

        Invoke-BGInfoTestCli $cliPath --config $configPath --no-apply | Out-Null
        Test-Path -LiteralPath (Join-Path -Path $outputDir -ChildPath 'volumes.png') | Should -BeTrue
    }

    It 'renders from a PowerShell script that returns configuration objects' {
        $sampleImage = Join-Path -Path $PSScriptRoot -ChildPath '..\..\Examples\Samples\TapC-Evotec-2560x1080.jpg'
        $sampleImage = (Resolve-Path -Path $sampleImage).Path
        $outputDir = Join-Path -Path $TestDrive -ChildPath 'script-cli'
        $scriptPath = Join-Path -Path $TestDrive -ChildPath 'bginfo-script.ps1'
        $moduleManifestPath = $Env:POWERBGINFO_TEST_MODULE
        if ([string]::IsNullOrWhiteSpace($moduleManifestPath)) {
            $moduleManifestPath = (Resolve-Path -Path (Join-Path -Path $PSScriptRoot -ChildPath '..\..\PowerBGInfo.psd1')).Path
        }
        $cliPath = Get-BGInfoTestCliPath

        @"
Import-Module '$($moduleManifestPath.Replace("'", "''"))' -Force
New-BGInfo {
    New-BGInfoValue -BuiltinValue HostName
} -FilePath '$($sampleImage.Replace("'", "''"))' -ConfigurationDirectory '$($outputDir.Replace("'", "''"))' -Target File -OutputFileName 'script-cli.png' -PassThru
"@ | Set-Content -LiteralPath $scriptPath -Encoding UTF8

        Invoke-BGInfoTestCli $cliPath --script $scriptPath --pwsh `
            (Get-BGInfoTestPowerShellPath) --no-apply | Out-Null
        Test-Path -LiteralPath (Join-Path -Path $outputDir -ChildPath 'script-cli.png') | Should -BeTrue
    }

    It 'exports json from a PowerShell script without rendering' {
        $scriptPath = Join-Path -Path $TestDrive -ChildPath 'bginfo-export-script.ps1'
        $moduleManifestPath = $Env:POWERBGINFO_TEST_MODULE
        if ([string]::IsNullOrWhiteSpace($moduleManifestPath)) {
            $moduleManifestPath = (Resolve-Path -Path (Join-Path -Path $PSScriptRoot -ChildPath '..\..\PowerBGInfo.psd1')).Path
        }
        $exportPath = Join-Path -Path $TestDrive -ChildPath 'script-export.json'
        $cliPath = Get-BGInfoTestCliPath

        @"
Import-Module '$($moduleManifestPath.Replace("'", "''"))' -Force
New-BGInfo {
    New-BGInfoValue -BuiltinValue HostName
} -ConfigurationDirectory '$($TestDrive.Replace("'", "''"))' -Target File -PassThru
"@ | Set-Content -LiteralPath $scriptPath -Encoding UTF8

        $result = Invoke-BGInfoTestCli $cliPath --script $scriptPath --pwsh `
            (Get-BGInfoTestPowerShellPath) --export-json $exportPath --export-only

        $result | Should -Be $exportPath
        Test-Path -LiteralPath $exportPath | Should -BeTrue
        (Get-Content -LiteralPath $exportPath -Raw) | Should -Match '"BuiltinValue"\s*:\s*"HostName"'
    }

    It 'renders from a PowerShell script using --module without importing the manifest' {
        $sampleImage = Join-Path -Path $PSScriptRoot -ChildPath '..\..\Examples\Samples\TapC-Evotec-2560x1080.jpg'
        $sampleImage = (Resolve-Path -Path $sampleImage).Path
        $outputDir = Join-Path -Path $TestDrive -ChildPath 'script-cli-module'
        $scriptPath = Join-Path -Path $TestDrive -ChildPath 'bginfo-script-module.ps1'
        $modulePath = $Env:POWERBGINFO_TEST_MODULE
        if ([string]::IsNullOrWhiteSpace($modulePath)) {
            $moduleFramework = if ($PSEdition -eq 'Core') { 'net10.0' } else { 'net472' }
            $modulePath = Join-Path -Path $PSScriptRoot -ChildPath "..\PowerBGInfo.PowerShell\bin\$testConfiguration\$moduleFramework\PowerBGInfo.PowerShell.dll"
            if (-not (Test-Path -LiteralPath $modulePath)) {
                $modulePath = Join-Path -Path $PSScriptRoot -ChildPath "..\PowerBGInfo.PowerShell\bin\$fallbackConfiguration\$moduleFramework\PowerBGInfo.PowerShell.dll"
            }
        }
        $cliPath = Get-BGInfoTestCliPath

        @"
New-BGInfo {
    New-BGInfoValue -BuiltinValue HostName
} -FilePath '$($sampleImage.Replace("'", "''"))' -ConfigurationDirectory '$($outputDir.Replace("'", "''"))' -Target File -OutputFileName 'script-cli-module.png' -PassThru
"@ | Set-Content -LiteralPath $scriptPath -Encoding UTF8

        Invoke-BGInfoTestCli $cliPath --script $scriptPath --module $modulePath --pwsh `
            (Get-BGInfoTestPowerShellPath) --no-apply | Out-Null
        Test-Path -LiteralPath (Join-Path -Path $outputDir -ChildPath 'script-cli-module.png') | Should -BeTrue
    }
}

Describe 'New-BGInfo legacy output' {
    It 'accepts legacy PSCustomObject entries' {
        $samplePath = Join-Path -Path $PSScriptRoot -ChildPath '..\..\Examples\Samples\TapC-Evotec-2560x1080.jpg'
        $outputDir = Join-Path -Path $TestDrive -ChildPath 'bginfo'
        $legacyEntry = [PSCustomObject]@{
            Type           = 'Values'
            Name           = 'Legacy'
            Value          = 'OK'
            Color          = 'Red'
            FontSize       = 12
            FontFamilyName = 'Calibri'
        }

        $result = New-BGInfo -BGInfoContent { $legacyEntry } -FilePath $samplePath -ConfigurationDirectory $outputDir -Target File
        Test-Path -LiteralPath $result | Should -BeTrue
    }
}
