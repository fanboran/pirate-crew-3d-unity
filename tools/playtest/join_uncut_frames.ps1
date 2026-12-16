[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$RunDirectory,
    [string]$FfmpegPath
)
$ErrorActionPreference = 'Stop'
$path = (Resolve-Path -LiteralPath $RunDirectory).Path
$last = Get-Content -LiteralPath (Join-Path $path 'timeline.tsv') -Tail 1 -Encoding utf8
if ($last -notmatch '^\d+\t[0-9.]+\tcomplete\tframes=(\d+)\s') {
    throw "这个录制没有完整结束：$last"
}
$expected = [int]$Matches[1]
$files = @(Get-ChildItem -LiteralPath $path -Filter '*.png' -File | Sort-Object Name)
if ($expected -lt 1 -or $files.Count -ne $expected) {
    throw "帧数不一致：磁盘 $($files.Count)，Unity $expected"
}
for ($i = 0; $i -lt $expected; $i++) {
    if ($files[$i].Name -ne ('{0:00000}.png' -f $i)) { throw "原始序列缺帧：$i" }
}
if ([string]::IsNullOrWhiteSpace($FfmpegPath)) {
    $found = Get-Command ffmpeg -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($found) { $FfmpegPath = $found.Source }
    elseif (Get-Command py -CommandType Application -ErrorAction SilentlyContinue) {
        $installed = & py -3.12 -c 'import imageio_ffmpeg; print(imageio_ffmpeg.get_ffmpeg_exe())'
        if ($LASTEXITCODE -eq 0) { $FfmpegPath = ([string]$installed).Trim() }
    }
}
if ([string]::IsNullOrWhiteSpace($FfmpegPath)) {
    throw '未找到 FFmpeg，请传可用的本地 -FfmpegPath，或将 ffmpeg 加入 PATH。'
}
$mp4 = Join-Path $path 'L08-1x-uncut.mp4'
if (Test-Path -LiteralPath $mp4) { throw "已有成片，不覆盖：$mp4" }

& $FfmpegPath -hide_banner -nostdin -loglevel error -n -framerate 24 -start_number 0 -i `
    (Join-Path $path '%05d.png') -map 0:v:0 -an -fps_mode passthrough -c:v libx264 -crf 14 `
    -pix_fmt yuv420p -movflags +faststart $mp4
if ($LASTEXITCODE -ne 0) { throw "FFmpeg 编码失败：$LASTEXITCODE" }

$decoded = & $FfmpegPath -hide_banner -nostdin -loglevel error -i $mp4 -map 0:v:0 -an `
    -progress pipe:1 -nostats -f null NUL
if ($LASTEXITCODE -ne 0) { throw "FFmpeg 解码失败：$LASTEXITCODE" }
$lastFrame = $decoded | Where-Object { $_ -match '^frame=' } | Select-Object -Last 1
if ($lastFrame -ne "frame=$expected" -or $decoded -notcontains 'dup_frames=0' -or
    $decoded -notcontains 'drop_frames=0') {
    throw "成片解码帧校验失败：$lastFrame，期望 $expected"
}
$seconds = [math]::Round($expected / 24.0, 3)
"验证完成：$expected 帧，24 fps，$seconds 秒，无音轨"
$mp4
