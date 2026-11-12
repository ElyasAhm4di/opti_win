# Tests Pester 5 : .\tests\OptiWin.Tests.ps1 via « Invoke-Pester -Path .\tests »
# Ils ne modifient ni le registre ni les fichiers de l'utilisateur.

BeforeAll {
    $script:Root = Split-Path -Parent $PSScriptRoot
    . (Join-Path $script:Root 'src\OptiWin.Core.ps1')
}

Describe 'Syntaxe' {
    It '<_> se parse sans erreur' -ForEach @(
        'OptiWin.ps1', 'src\OptiWin.Core.ps1', 'tweaks\Explorateur.ps1', 'tweaks\Interface.ps1',
        'tweaks\Recherche.ps1', 'tweaks\Interruptions.ps1', 'tweaks\Terminal.ps1', 'tweaks\Applications.ps1'
    ) {
        $errors = $null
        $null = [System.Management.Automation.Language.Parser]::ParseFile((Join-Path $script:Root $_), [ref]$null, [ref]$errors)
        $errors | Should -BeNullOrEmpty
    }

    It 'les scripts ont un BOM UTF-8 (accents corrects sous Windows PowerShell 5.1)' {
        Get-ChildItem -Path $script:Root -Filter *.ps1 -Recurse | ForEach-Object {
            $bytes = [IO.File]::ReadAllBytes($_.FullName)
            ($bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) | Should -BeTrue -Because $_.Name
        }
    }
}

Describe 'Définitions des réglages' {
    BeforeAll { $script:Tweaks = @(Get-OWTweakDefinitions -Root $script:Root) }

    It 'charge tous les modules' {
        ($script:Tweaks | ForEach-Object { $_.Module } | Sort-Object -Unique).Count | Should -Be $script:OWModules.Count
    }

    It 'chaque réglage a un identifiant préfixé par son module, un titre et une explication' {
        foreach ($t in $script:Tweaks) {
            $t.Id | Should -BeLike "$($t.Module.ToLowerInvariant()).*"
            $t.Id | Should -Match '^[a-z0-9.-]+$'
            $t.Title | Should -Not -BeNullOrEmpty
            $t.Why | Should -Not -BeNullOrEmpty -Because $t.Id
        }
    }

    It 'les entrées de registre sont valides' {
        foreach ($t in @($script:Tweaks | Where-Object { $_.Kind -eq 'Registry' })) {
            @($t.Registry).Count | Should -BeGreaterThan 0 -Because $t.Id
            foreach ($e in $t.Registry) {
                $e.Path | Should -Match '^HK(CU|LM)\\' -Because $t.Id
                $e.Type | Should -BeIn @('DWord', 'QWord', 'String', 'ExpandString') -Because $t.Id
            }
        }
    }

    It 'tout réglage écrivant dans HKLM ou dans les stratégies est marqué Admin' {
        foreach ($t in @($script:Tweaks | Where-Object { $_.Kind -eq 'Registry' })) {
            $needsAdmin = @($t.Registry | Where-Object { $_.Path -like 'HKLM\*' -or $_.Path -like 'HKCU\Software\Policies\*' }).Count -gt 0
            if ($needsAdmin) { $t.Admin | Should -BeTrue -Because $t.Id }
        }
    }

    It 'les réglages personnalisés fournissent Test et Apply' {
        foreach ($t in @($script:Tweaks | Where-Object { $_.Kind -eq 'Custom' })) {
            $t.Test | Should -BeOfType [scriptblock]
            $t.Apply | Should -BeOfType [scriptblock]
        }
    }

    It 'les installations et désinstallations nomment leur paquet' {
        foreach ($t in @($script:Tweaks | Where-Object { $_.Kind -eq 'Winget' })) { $t.PackageId | Should -Not -BeNullOrEmpty }
        foreach ($t in @($script:Tweaks | Where-Object { $_.Kind -eq 'Appx' })) { $t.PackageName | Should -Not -BeNullOrEmpty }
    }

    It 'aucune installation ni désinstallation n est recommandée par défaut' {
        @($script:Tweaks | Where-Object { $_.Kind -in 'Winget', 'Appx' -and $_.Recommended }) | Should -BeNullOrEmpty
    }
}

Describe 'Bloc de profil PowerShell' {
    It 'est en ASCII pur' {
        @($script:OWProfileBody.ToCharArray() | Where-Object { [int]$_ -gt 127 }) | Should -BeNullOrEmpty
    }

    It 'est du PowerShell valide' {
        $errors = $null
        $null = [System.Management.Automation.Language.Parser]::ParseInput($script:OWProfileBody, [ref]$null, [ref]$errors)
        $errors | Should -BeNullOrEmpty
    }

    It 's ajoute à un profil vide' {
        $block = Get-OWProfileBlock
        Set-OWBlockInText '' $block | Should -Be ($block + "`r`n")
    }

    It 's ajoute après le contenu existant et se retire sans le modifier' {
        $original = "Set-Location C:\dev`r`n"
        $block = Get-OWProfileBlock
        $with = Set-OWBlockInText $original $block
        $with.StartsWith($original) | Should -BeTrue
        $with.Contains($block) | Should -BeTrue
        Remove-OWBlockFromText $with | Should -Be ($original + "`r`n")
    }

    It 'est idempotent et remplace une ancienne version du bloc' {
        $old = "avant`r`n$($script:OWProfileBegin)`r`nancien`r`n$($script:OWProfileEnd)`r`napres`r`n"
        $block = Get-OWProfileBlock
        $once = Set-OWBlockInText $old $block
        $twice = Set-OWBlockInText $once $block
        $twice | Should -Be $once
        $once | Should -Be "avant`r`n$block`r`napres`r`n"
    }
}
