# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

<#
.SYNOPSIS
  Makes degraded copies of a labelled corpus that imitate a speaker heard through a laptop microphone, for measuring
  what the microphone's level stage (MicrophoneLevel) costs and gains with `traykey --eval ... --as-microphone`.

.DESCRIPTION
  Reads a manifest (`<path> | <key> | <bpm>`, paths relative to the manifest's folder), keeps every -Every'th track, and
  writes, for each set, a folder of float WAV files (mono, 22,050 Hz, so nothing clips and nothing is rounded at a low
  level) and a manifest beside them that names the same truth:

    speaker  a speaker in a room, 2 m from a microphone: 90 Hz to 14 kHz, four echoes, loudness -26 LUFS, and pink noise of
             amplitude 0.02 (about 13 dB below the music)
    phone    as speaker, but the band is 350 Hz to 9 kHz: a phone's own speaker
    quiet    speaker, 24 dB quieter (the music about -50 dBFS RMS)
    far      speaker, 40 dB quieter
    room     ten files of 60 s of pink noise at -85 dBFS RMS and no label: a quiet room, where nothing must be found

  With -Rooms it makes only the sets of rooms (room-synth, room-real, talk, speaker-room, switch-on; described where they are made,
  below) and needs, for the last two, the speaker set already made in -Out; the DEMAND recordings are read from -Demand, where
  tools/datasets/fetch-demand.ps1 puts them, and whatever environments are not there are left out. -Rooms with -Sets makes only the room
  sets named (`-Rooms -Sets talk`).

  A developer tool: it needs ffmpeg (Chocolatey usually puts it in C:\ProgramData\chocolatey\bin), writes about 0.9 GB for each set of
  a corpus of 334, and nothing it writes is ever committed. Put -Out outside the repository.

.EXAMPLE
  pwsh tools/datasets/make-mic-proxy.ps1 -Manifest $env:USERPROFILE\datasets\gtzan\manifest.txt -Out $env:USERPROFILE\datasets\gtzan-mic -Every 3
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Manifest,
    [Parameter(Mandatory)] [string] $Out,
    [ValidateRange(1, 1000)] [int] $Every = 3,
    [ValidateSet('speaker', 'phone', 'quiet', 'far', 'room', 'room-synth', 'room-real', 'talk', 'speaker-room', 'switch-on')] [string[]] $Sets = @('speaker', 'phone', 'quiet', 'far', 'room'),
    [ValidateRange(1, 32)] [int] $Jobs = 6,
    [switch] $Rooms,
    [string] $Demand = (Join-Path $env:USERPROFILE 'datasets\demand'),
    [ValidateRange(1, 1000)] [int] $RoomEvery = 6
)

$ErrorActionPreference = 'Stop'

$ffmpeg = (Get-Command ffmpeg -ErrorAction SilentlyContinue)?.Source
if (-not $ffmpeg -and (Test-Path 'C:\ProgramData\chocolatey\bin\ffmpeg.exe')) { $ffmpeg = 'C:\ProgramData\chocolatey\bin\ffmpeg.exe' }
if (-not $ffmpeg) { throw 'ffmpeg is not on PATH (Chocolatey usually puts it in C:\ProgramData\chocolatey\bin).' }

# A speaker in a room: the band, four echoes, and a loudness that is the same for every track.
$room = 'aecho=0.8:0.7:19|37|61|97:0.35|0.25|0.18|0.1,loudnorm=I=-26:TP=-3:LRA=11,aresample=22050'
$band = @{
    speaker = 'highpass=f=90:poles=2,lowpass=f=14000'
    phone   = 'highpass=f=350:poles=2,highpass=f=350:poles=2,lowpass=f=9000'
}
# Gain after the noise is mixed in: the whole speaker-and-noise signal is turned down, as a quieter or a farther speaker is.
$gain = @{ speaker = 0; phone = 0; quiet = -24; far = -40 }

$manifestFolder = Split-Path -Parent (Resolve-Path $Manifest)
$tracks = @(Get-Content $Manifest | Where-Object { $_.Trim() } | ForEach-Object {
        $parts = $_ -split '\|' | ForEach-Object { $_.Trim() }
        [pscustomobject]@{ Path = Join-Path $manifestFolder $parts[0]; Rest = ($parts | Select-Object -Skip 1) -join ' | ' }
    })
$kept = @(for ($i = 0; $i -lt $tracks.Count; $i += $Every) { $tracks[$i] })
Write-Host "$($kept.Count) of $($tracks.Count) tracks (every $Every)."

if ($Rooms -and -not $PSBoundParameters.ContainsKey('Sets')) { $Sets = @('room-synth', 'room-real', 'talk', 'speaker-room', 'switch-on') }

foreach ($set in $Sets | Where-Object { $_ -in 'speaker', 'phone', 'quiet', 'far' }) {
    $folder = Join-Path $Out $set
    New-Item -ItemType Directory -Force $folder | Out-Null
    $bandFilter = if ($set -eq 'phone') { $band.phone } else { $band.speaker }
    $chain = "$($bandFilter),$room"
    $volume = $gain[$set]
    Write-Host "$set ..."
    $made = $kept | ForEach-Object -Parallel {
        $track = $_
        $name = [IO.Path]::GetFileNameWithoutExtension($track.Path)
        $target = Join-Path $using:folder "$name.wav"
        # The noise is the same for a track in every set (seeded by its name), so the sets differ in nothing else.
        $seed = ($name.ToCharArray() | ForEach-Object { [int]$_ } | Measure-Object -Sum).Sum
        $graph = "[0:a]aformat=channel_layouts=mono,$($using:chain)[m];anoisesrc=c=pink:a=0.02:r=22050:seed=$seed[n];" +
            "[m][n]amix=inputs=2:duration=first:normalize=0,volume=$($using:volume)dB[out]"
        & $using:ffmpeg -v error -y -i $track.Path -filter_complex $graph -map '[out]' -ac 1 -ar 22050 -c:a pcm_f32le $target
        if ($LASTEXITCODE -ne 0) { throw "ffmpeg failed on $($track.Path)" }
        [pscustomobject]@{ Target = $target; Rest = $track.Rest }
    } -ThrottleLimit $Jobs
    $made | Sort-Object Target | ForEach-Object { "$($_.Target) | $($_.Rest)" } | Set-Content (Join-Path $Out "manifest-$set.txt")
    Write-Host "  $($made.Count) files, manifest-$set.txt"
}

if ($Sets -contains 'room') {
    $folder = Join-Path $Out 'room'
    New-Item -ItemType Directory -Force $folder | Out-Null
    $lines = foreach ($n in 1..10) {
        $target = Join-Path $folder ('room-{0:00}.wav' -f $n)
        # anoisesrc's pink noise at amplitude 0.02 measures -48.27 dBFS RMS, so amplitude 0.00029 is -85 dBFS.
        & $ffmpeg -v error -y -f lavfi -i "anoisesrc=d=60:c=pink:a=0.00029:r=22050:seed=$n" -ac 1 -c:a pcm_f32le $target
        if ($LASTEXITCODE -ne 0) { throw "ffmpeg failed on $target" }
        "$target | - | -"
    }
    $lines | Set-Content (Join-Path $Out 'manifest-room.txt')
    Write-Host "room: 10 files, manifest-room.txt"
}

if ($Rooms) {
    # Rooms heard through a microphone, to measure what the room's floor (RoomFloor) does: whether a room with only its own sound comes
    # out as silence, and whether music in a room still comes out as music. All float WAV, mono, 22,050 Hz.
    #
    #   room-synth    five steady noises at the levels of real rooms: pink at -55 and -45, brown at -50, white at -62 dBFS RMS, and a
    #                 fan (brown noise with a 120 and a 240 Hz hum and a 187 Hz blade tone) at -55; 60 s each, no label
    #   room-real     for each DEMAND environment found under -Demand (<ENV>\ch01.wav, made by fetch-demand.ps1): four 60 s cuts
    #                 at -65, -55 and -45 dBFS RMS, no label. Quiet indoor rooms only (the office, kitchen, living room, hallway,
    #                 washing room): an office has people in it, so what it does to the floor is the hard case
    #   talk          the meeting room and the cafeteria at -50 dBFS RMS, four cuts each: reported, never gated (talk close to a
    #                 microphone stands above any room)
    #   speaker-room  every -RoomEvery'th clip of the speaker set (needs it in -Out) at -45 dBFS RMS mixed with a room-real cut at
    #                 -55 (10 dB under the music) and at -50 (5 dB): labelled as the clip
    #   switch-on     15 s of a room cut at -55, then a speaker-room clip at -45 for 30 s: the stage switched on in a room, with the
    #                 first key's time to measure; labelled as the clip
    $demandRoot = (Resolve-Path $Demand -ErrorAction SilentlyContinue)?.Path
    $levelOf = {
        param($path)
        $text = & $ffmpeg -hide_banner -nostats -i $path -af 'astats=measure_overall=RMS_level' -f null - 2>&1 | Out-String
        if ($text -notmatch 'RMS level dB:\s*(-?[\d.]+)') { throw "could not measure the level of $path" }
        [double]$Matches[1]
    }
    # Writes <inputArgs> as float WAV at 22,050 Hz mono at the given RMS level.
    $atLevel = {
        param([string[]]$inputArgs, [double]$db, [string]$target, [string]$filter)
        $plain = Join-Path ([IO.Path]::GetTempPath()) ("kft-level-{0}.wav" -f [guid]::NewGuid().ToString('N'))
        try {
            & $ffmpeg -v error -y @inputArgs -af "aformat=channel_layouts=mono,aresample=22050$filter" -ac 1 -c:a pcm_f32le $plain
            if ($LASTEXITCODE -ne 0) { throw "ffmpeg failed on $inputArgs" }
            $gain = $db - (& $levelOf $plain)
            & $ffmpeg -v error -y -i $plain -af "volume=$($gain.ToString('F2', [Globalization.CultureInfo]::InvariantCulture))dB" -c:a pcm_f32le $target
            if ($LASTEXITCODE -ne 0) { throw "ffmpeg failed on $target" }
        } finally { Remove-Item $plain -ErrorAction SilentlyContinue }
    }
    $inv = [Globalization.CultureInfo]::InvariantCulture

    if ($Sets -contains 'room-synth') {
        $folder = Join-Path $Out 'room-synth'
        New-Item -ItemType Directory -Force $folder | Out-Null
        $noises = [ordered]@{
            'pink-55'  = @('anoisesrc=d=60:c=pink:a=0.5:r=22050:seed=1', -55, '')
            'pink-45'  = @('anoisesrc=d=60:c=pink:a=0.5:r=22050:seed=2', -45, '')
            'brown-50' = @('anoisesrc=d=60:c=brown:a=0.5:r=22050:seed=3', -50, '')
            'white-62' = @('anoisesrc=d=60:c=white:a=0.5:r=22050:seed=4', -62, '')
        }
        $lines = foreach ($name in $noises.Keys) {
            $target = Join-Path $folder "$name.wav"
            & $atLevel @('-f', 'lavfi', '-i', $noises[$name][0]) $noises[$name][1] $target ''
            "$target | - | -"
        }
        $fan = Join-Path $folder 'fan-55.wav'
        $fanGraph = 'anoisesrc=d=60:c=brown:a=0.5:r=22050:seed=5[n];sine=f=120:d=60:r=22050,volume=0.05[h1];sine=f=240:d=60:r=22050,volume=0.03[h2];sine=f=187:d=60:r=22050,volume=0.04[b];[n][h1][h2][b]amix=inputs=4:normalize=0[out]'
        $fanRaw = Join-Path $folder 'fan-raw.wav'
        & $ffmpeg -v error -y -filter_complex $fanGraph -map '[out]' -ac 1 -c:a pcm_f32le $fanRaw
        & $atLevel @('-i', $fanRaw) -55 $fan ''
        Remove-Item $fanRaw
        $lines += "$fan | - | -"
        $lines | Set-Content (Join-Path $Out 'manifest-room-synth.txt')
        Write-Host "room-synth: $($lines.Count) files"
    }

    $quiet = 'DLIVING', 'DKITCHEN', 'DWASHING', 'OOFFICE', 'OHALLWAY'
    $talkers = 'OMEETING', 'PCAFETER'
    $cut = {
        param($env, [int]$startSeconds, [double]$db, [string]$target)
        & $atLevel @('-ss', "$startSeconds", '-t', '60', '-i', (Join-Path $demandRoot "$env\ch01.wav")) $db $target ''
    }
    $present = @(if ($demandRoot) { $quiet | Where-Object { Test-Path (Join-Path $demandRoot "$_\ch01.wav") } })

    if ($Sets -contains 'room-real') {
        $folder = Join-Path $Out 'room-real'
        New-Item -ItemType Directory -Force $folder | Out-Null
        $lines = foreach ($env in $present) {
            foreach ($db in -65, -55, -45) {
                foreach ($start in 0, 60, 120, 180) {
                    $target = Join-Path $folder ("{0}-{1}-{2}.wav" -f $env, $db, $start)
                    & $cut $env $start $db $target
                    "$target | - | -"
                }
            }
        }
        $lines | Set-Content (Join-Path $Out 'manifest-room-real.txt')
        Write-Host "room-real: $(@($lines).Count) files from $($present -join ', ')"
    }

    if ($Sets -contains 'talk') {
        $folder = Join-Path $Out 'talk'
        New-Item -ItemType Directory -Force $folder | Out-Null
        $lines = foreach ($env in $talkers | Where-Object { $demandRoot -and (Test-Path (Join-Path $demandRoot "$_\ch01.wav")) }) {
            foreach ($start in 0, 60, 120, 180) {
                $target = Join-Path $folder ("{0}-{1}.wav" -f $env, $start)
                & $cut $env $start -50 $target
                "$target | - | -"
            }
        }
        $lines | Set-Content (Join-Path $Out 'manifest-talk.txt')
        Write-Host "talk: $(@($lines).Count) files"
    }

    $speakerManifest = Join-Path $Out 'manifest-speaker.txt'
    if ((($Sets -contains 'speaker-room') -or ($Sets -contains 'switch-on')) -and $present.Count -gt 0 -and (Test-Path $speakerManifest)) {
        $clips = @(Get-Content $speakerManifest | Where-Object { $_.Trim() })
        $kept = @(for ($i = 0; $i -lt $clips.Count; $i += $RoomEvery) { $clips[$i] })
        if ($Sets -contains 'speaker-room') {
            foreach ($margin in 10, 5) {
                $folder = Join-Path $Out "speaker-room-$margin"
                New-Item -ItemType Directory -Force $folder | Out-Null
                $lines = for ($n = 0; $n -lt $kept.Count; $n++) {
                    $parts = $kept[$n] -split '\|' | ForEach-Object { $_.Trim() }
                    $env = $present[$n % $present.Count]
                    $name = [IO.Path]::GetFileNameWithoutExtension($parts[0])
                    $target = Join-Path $folder "$name.wav"
                    $roomCut = Join-Path ([IO.Path]::GetTempPath()) ('kft-roomcut-{0}.wav' -f [guid]::NewGuid().ToString('N'))
                    $music = Join-Path ([IO.Path]::GetTempPath()) ('kft-music-{0}.wav' -f [guid]::NewGuid().ToString('N'))
                    try {
                        & $cut $env (($n * 7) % 230) (-45 - $margin) $roomCut
                        & $atLevel @('-i', $parts[0]) -45 $music ''
                        & $ffmpeg -v error -y -i $music -i $roomCut -filter_complex '[0][1]amix=inputs=2:duration=first:normalize=0' -ac 1 -c:a pcm_f32le $target
                        if ($LASTEXITCODE -ne 0) { throw "ffmpeg failed on $target" }
                    } finally { Remove-Item $roomCut, $music -ErrorAction SilentlyContinue }
                    "$target | $($parts[1]) | $($parts[2])"
                }
                $lines | Set-Content (Join-Path $Out "manifest-speaker-room-$margin.txt")
                Write-Host "speaker-room-$margin (the room $margin dB under the music): $(@($lines).Count) files"
            }
        }

        if ($Sets -contains 'switch-on') {
            $folder = Join-Path $Out 'switch-on'
            New-Item -ItemType Directory -Force $folder | Out-Null
            $lines = for ($n = 0; $n -lt $kept.Count; $n++) {
                $parts = $kept[$n] -split '\|' | ForEach-Object { $_.Trim() }
                $env = $present[$n % $present.Count]
                $name = [IO.Path]::GetFileNameWithoutExtension($parts[0])
                $target = Join-Path $folder "$name.wav"
                $roomCut = Join-Path ([IO.Path]::GetTempPath()) ('kft-roomcut-{0}.wav' -f [guid]::NewGuid().ToString('N'))
                $music = Join-Path ([IO.Path]::GetTempPath()) ('kft-music-{0}.wav' -f [guid]::NewGuid().ToString('N'))
                try {
                    & $cut $env (($n * 11) % 230) -55 $roomCut
                    & $atLevel @('-t', '30', '-i', $parts[0]) -45 $music ''
                    # 15 s of the room alone, then the music (at -45) over the room (at -55): the music starts at 15 s
                    & $ffmpeg -v error -y -i $roomCut -i $music -filter_complex '[1]adelay=15000[m];[0][m]amix=inputs=2:duration=longest:normalize=0,atrim=0:45' -ac 1 -c:a pcm_f32le $target
                    if ($LASTEXITCODE -ne 0) { throw "ffmpeg failed on $target" }
                } finally { Remove-Item $roomCut, $music -ErrorAction SilentlyContinue }
                "$target | $($parts[1]) | $($parts[2])"
            }
            $lines | Set-Content (Join-Path $Out 'manifest-switch-on.txt')
            Write-Host "switch-on: $(@($lines).Count) files (the music starts at 15 s)"
        }
    }
}
