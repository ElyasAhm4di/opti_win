# Tests Pester 5 du moteur PowerShell :  Invoke-Pester -Path .\tests
# Ils ne modifient ni le registre ni les fichiers de l'utilisateur.

BeforeAll {
    $script:Root = Split-Path -Parent $PSScriptRoot
    . (Join-Path (Join-Path $script:Root 'src') 'OptiWin.Core.ps1')
    . (Join-Path (Join-Path $script:Root 'src') 'OptiWin.Server.ps1')
}

Describe 'Syntaxe' {
    It '<_> se parse sans erreur' -ForEach @(
        'OptiWin.ps1', 'OptiWin.Gui.ps1', 'src\OptiWin.Core.ps1', 'src\OptiWin.Server.ps1'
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

Describe 'Définitions des réglages (data/*.json)' {
    BeforeAll {
        $script:Data = Get-OWData -Root $script:Root
        $script:Tweaks = @($script:Data.Tweaks)
    }

    It 'charge toutes les rubriques' {
        @($script:Data.Modules).Count | Should -Be $script:OWModuleKeys.Count
        ($script:Tweaks | ForEach-Object { $_.Module } | Sort-Object -Unique).Count | Should -Be $script:OWModuleKeys.Count
    }

    It 'chaque réglage a un identifiant préfixé par sa rubrique, un titre et une explication' {
        foreach ($t in $script:Tweaks) {
            $t.Id | Should -BeLike "$($t.Module.ToLowerInvariant()).*"
            $t.Id | Should -Match '^[a-z0-9.-]+$'
            $t.Title | Should -Not -BeNullOrEmpty
            $t.Why | Should -Not -BeNullOrEmpty -Because $t.Id
        }
    }

    It 'les entrées de registre sont valides' {
        foreach ($t in @($script:Tweaks | Where-Object { $_.Kind -eq 'Registry' })) {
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

    It 'les réglages administrateur sont de simples valeurs de registre (rejouables en mode élevé)' {
        foreach ($t in @($script:Tweaks | Where-Object { $_.Admin })) { $t.Kind | Should -Be 'Registry' -Because $t.Id }
    }

    It 'aucune installation ni désinstallation ni réglage avancé n est recommandé' {
        @($script:Tweaks | Where-Object { ($_.Kind -in 'Winget', 'Appx' -or $_.Advanced) -and $_.Recommended }) | Should -BeNullOrEmpty
    }

    It 'décrit concrètement ce que fait chaque réglage' {
        foreach ($t in $script:Tweaks) {
            $lines = @(Get-OWTechLines $t)
            $lines.Count | Should -BeGreaterThan 0 -Because $t.Id
            $lines | ForEach-Object { $_ | Should -Not -BeNullOrEmpty -Because $t.Id }
        }
    }
}

Describe 'Données envoyées à l interface' {
    It 'un réglage se convertit avec tous les champs attendus par ui/app.js' {
        $data = Get-OWData -Root $script:Root
        $t = $data.Tweaks | Where-Object { $_.Id -eq 'explorateur.extensions' }
        $status = [pscustomobject]@{ Status = 'AFaire'; Reason = $null }
        $dto = ConvertTo-OWTweakDto $t $status @{}
        $json = $dto | ConvertTo-Json -Depth 8 | ConvertFrom-Json
        foreach ($field in 'id', 'module', 'section', 'title', 'why', 'recommended', 'advanced', 'admin', 'reversible', 'kind', 'restart', 'warning', 'preview', 'tech', 'status', 'reason', 'byOptiWin', 'appliedAt') {
            $json.PSObject.Properties.Name | Should -Contain $field
        }
        $json.kind | Should -Be 'Registry'
        $json.byOptiWin | Should -BeFalse
        @($json.tech)[0] | Should -Match 'HideFileExt = 0$'
    }

    It 'la date d application reste au format ISO' {
        $data = Get-OWData -Root $script:Root
        $t = $data.Tweaks | Where-Object { $_.Id -eq 'explorateur.extensions' }
        $state = @{ 'explorateur.extensions' = [pscustomobject]@{ AppliedAt = [datetime]'2026-11-12T14:02:00'; Order = 1 } }
        $dto = ConvertTo-OWTweakDto $t ([pscustomobject]@{ Status = 'Applique'; Reason = $null }) $state
        $dto.byOptiWin | Should -BeTrue
        $dto.appliedAt | Should -Be '2026-11-12T14:02:00'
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
