class_name SfxSynth
extends Node

# 程序化合成音效模块（零外部音频依赖，带连锁音阶递增与打击感低频冲击）

const SAMPLE_RATE := 22050
var _streams: Dictionary = {}
var _players: Array[AudioStreamPlayer] = []
var _cursor: int = 0

func _ready() -> void:
	for i in range(8):
		var p := AudioStreamPlayer.new()
		p.volume_db = -8.0
		add_child(p)
		_players.append(p)
	_bake_all()

func play(sfx_name: String, pitch_scale: float = 1.0, vol_db: float = -8.0) -> void:
	if not _streams.has(sfx_name) or _players.is_empty():
		return
	var p := _players[_cursor]
	_cursor = (_cursor + 1) % _players.size()
	p.stream = _streams[sfx_name]
	p.pitch_scale = pitch_scale
	p.volume_db = vol_db
	p.play()

func _bake_all() -> void:
	_streams["click"] = _make_tone(0.055, 680.0, 920.0, 0.28, false)
	_streams["slide"] = _make_tone(0.075, 420.0, 620.0, 0.25, false)
	_streams["locked"] = _make_tone(0.09, 170.0, 120.0, 0.35, true)
	_streams["jump"] = _make_tone(0.16, 220.0, 560.0, 0.35, false)
	_streams["throw"] = _make_tone(0.14, 520.0, 240.0, 0.28, true)
	_streams["boom"] = _make_boom(0.36, 130.0)
	_streams["chain"] = _make_boom(0.42, 180.0)
	_streams["splash"] = _make_noise_sweep(0.28, 0.4)
	_streams["zap"] = _make_tone(0.18, 1200.0, 320.0, 0.32, true)
	_streams["anchor"] = _make_boom(0.25, 95.0)
	_streams["win"] = _make_chord([523.25, 659.25, 783.99, 1046.5], 0.45)
	_streams["unlock"] = _make_chord([587.33, 739.99, 880.0, 1174.66], 0.50)

func _make_wav(samples: PackedByteArray) -> AudioStreamWAV:
	var wav := AudioStreamWAV.new()
	wav.format = AudioStreamWAV.FORMAT_16_BITS
	wav.mix_rate = SAMPLE_RATE
	wav.stereo = false
	wav.data = samples
	return wav

func _make_tone(dur: float, f0: float, f1: float, amp: float, noisy: bool) -> AudioStreamWAV:
	var count := int(dur * SAMPLE_RATE)
	var data := PackedByteArray()
	data.resize(count * 2)
	var phase := 0.0
	for i in range(count):
		var t := float(i) / float(count)
		var freq := lerpf(f0, f1, t)
		phase += TAU * freq / float(SAMPLE_RATE)
		var env := pow(1.0 - t, 1.5)
		var v := sin(phase)
		if noisy:
			v = v * 0.65 + (randf() * 2.0 - 1.0) * 0.35
		var s := clampi(int(v * env * amp * 32767.0), -32767, 32767)
		data.encode_s16(i * 2, s)
	return _make_wav(data)

func _make_boom(dur: float, start_freq: float) -> AudioStreamWAV:
	var count := int(dur * SAMPLE_RATE)
	var data := PackedByteArray()
	data.resize(count * 2)
	var phase := 0.0
	var lp := 0.0
	for i in range(count):
		var t := float(i) / float(count)
		var freq := lerpf(start_freq, 32.0, pow(t, 0.6))
		phase += TAU * freq / float(SAMPLE_RATE)
		var n := randf() * 2.0 - 1.0
		lp = lp * 0.78 + n * 0.22
		var env := pow(1.0 - t, 1.8)
		var v := (sin(phase) * 0.65 + lp * 0.75) * env * 0.7
		var s := clampi(int(v * 32767.0), -32767, 32767)
		data.encode_s16(i * 2, s)
	return _make_wav(data)

func _make_noise_sweep(dur: float, amp: float) -> AudioStreamWAV:
	var count := int(dur * SAMPLE_RATE)
	var data := PackedByteArray()
	data.resize(count * 2)
	var lp := 0.0
	for i in range(count):
		var t := float(i) / float(count)
		var n := randf() * 2.0 - 1.0
		lp = lp * lerpf(0.3, 0.88, t) + n * (1.0 - lerpf(0.3, 0.88, t))
		var env := sin(t * PI) * (1.0 - t * 0.4)
		var s := clampi(int(lp * env * amp * 32767.0), -32767, 32767)
		data.encode_s16(i * 2, s)
	return _make_wav(data)

func _make_chord(freqs: Array, dur: float) -> AudioStreamWAV:
	var count := int(dur * SAMPLE_RATE)
	var data := PackedByteArray()
	data.resize(count * 2)
	for i in range(count):
		var t := float(i) / float(count)
		var sec := float(i) / float(SAMPLE_RATE)
		var v := 0.0
		for idx in range(freqs.size()):
			var delay := idx * 0.045
			if sec >= delay:
				var lt := clampf((sec - delay) / (dur - delay), 0.0, 1.0)
				v += sin(TAU * float(freqs[idx]) * (sec - delay)) * pow(1.0 - lt, 1.4)
		v = v / float(freqs.size()) * 0.55
		var s := clampi(int(v * 32767.0), -32767, 32767)
		data.encode_s16(i * 2, s)
	return _make_wav(data)
