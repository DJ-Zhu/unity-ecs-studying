param([switch]$ValidateOnly)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$generator = Join-Path $project 'Tools/Luban/Luban/Luban.dll'
$config = Join-Path $PSScriptRoot 'luban.conf'
$stage = Join-Path $project ('Logs/LubanExport/' + [Guid]::NewGuid().ToString('N'))
if (!(Test-Path -LiteralPath $generator)) { throw '缺少项目内的 Luban 5.1.0 工具，请参阅 DataTables/README.md。' }

# bean / table / enum 由 luban.conf 指向 Defines 下的三张 Excel 定义表。
# 数据文件、字段类型、主键和引用均在表内维护，本脚本只负责生成和发布。
$arguments = @(
    '--conf', $config
    '-t', 'client'
    '-c', 'cs-simple-json'
    '-d', 'json'
    '--strict'
    '--errorFormat', 'json'
    '-x', "outputCodeDir=$stage/Code"
    '-x', "outputDataDir=$stage/Data"
)

# 先输出到临时目录；导出失败时不触碰 Unity 正在使用的配置。
& dotnet $generator @arguments
if ($LASTEXITCODE -ne 0) { throw "Luban 导出失败，退出码 $LASTEXITCODE。Unity 配置未更新。" }
if ($ValidateOnly) { Write-Output 'Luban schema、主键与引用检查通过（未发布到 Unity）。'; exit 0 }

$codeDir = Join-Path $project 'Assets/ArenaDemo/Runtime/Generated'
$dataDir = Join-Path $project 'Assets/ArenaDemo/Resources/ArenaTables'
New-Item -ItemType Directory -Path $codeDir,$dataDir -Force | Out-Null
Get-ChildItem -LiteralPath "$stage/Code" -Filter '*.cs' | Copy-Item -Destination $codeDir -Force
Get-ChildItem -LiteralPath "$stage/Data" -Filter '*.json' | Copy-Item -Destination $dataDir -Force
Write-Output '导出完成。回到 Unity 等待导入；下一次开局使用新配置。怪物玩法数值还会在开局时校验，关卡波次维护于 ArenaLevels JSON。'

