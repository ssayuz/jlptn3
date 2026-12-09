# 사용법: .\publish.ps1 02   → 빌드, README 표에 회차 추가, 커밋, 푸시
param([Parameter(Mandatory)][string]$No)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
Push-Location "$root\tool"
dotnet run -- $No
if ($LASTEXITCODE -ne 0) { Pop-Location; throw "build failed" }
Pop-Location

$n = [int]$No
$row = "| ${n}회 | [전체]($No/N3模試_第${No}回_問題用紙.pdf) | [문자·어휘]($No/N3模試_第${No}回_1_文字・語彙.pdf) | [문법]($No/N3模試_第${No}回_2_文法.pdf) | [독해]($No/N3模試_第${No}回_3_読解.pdf) | [청해]($No/N3模試_第${No}回_4_聴解.pdf) | [답안지]($No/N3模試_第${No}回_解答用紙.pdf) | [MP3]($No/N3模試_第${No}回_聴解.mp3) | [PDF]($No/N3模試_第${No}回_解答・スクリプト・単語.pdf) | - |"
$readme = Get-Content "$root\README.md" -Encoding UTF8
if (-not ($readme -match [regex]::Escape("| ${n}회 |"))) {
    $last = ($readme | Select-String '^\| \d+회 \|' | Select-Object -Last 1).LineNumber
    $out = $readme[0..($last - 1)] + $row + $readme[$last..($readme.Count - 1)]
    [IO.File]::WriteAllLines("$root\README.md", $out, (New-Object Text.UTF8Encoding $false))
}

$ErrorActionPreference = 'Continue'
Push-Location $root
git add -A
git commit -q -m "Add N3 mock exam $n`n`nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
git push -q origin main
Pop-Location
