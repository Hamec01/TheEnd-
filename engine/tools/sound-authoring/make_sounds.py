"""Makes engine/assets/sounds-v1 from the recordings of the old game: mono 16-bit WAV, silence cut off, one loudness for each kind of sound.
Run from engine/: python tools/sound-authoring/make_sounds.py   (needs ffmpeg)"""
import array, json, math, os, subprocess, wave

SRC, OUT, RATE = '../apps/frontend/public/', 'assets/sounds-v1/', 44100
UI, INV, FIGHT, STEP = 'audio/sfx/ui/', 'audio/sfx/inventory/', 'audio/sfx/combat/', 'audio/sfx/footsteps/'
# name: file, from second, to second (None: the end), loudness of the loudest tenth of a second in dB
SOUNDS = {
    'click': (UI + 'click_primary.ogg', 0, None, -22), 'open': (UI + 'open_menu.ogg', 0, None, -21), 'close': (UI + 'close_menu.ogg', 0, None, -21), 'tab': (UI + 'tab_switch.ogg', 0, None, -22),
    'confirm': (UI + 'confirm.ogg', 0, None, -20), 'error': (UI + 'error.ogg', 0, None, -22), 'notice': (UI + 'notification.ogg', 0, None, -18), 'buy': (UI + 'purchase.ogg', 0, None, -17),
    'pickup': (INV + 'pickup_item.ogg', 0, None, -20), 'drop': (INV + 'drop_item.ogg', .5, None, -19), 'wear': (INV + 'equip_armor.ogg', 0, .8, -18), 'wield': (INV + 'equip_weapon.ogg', 0, .8, -18),
    'takeoff': (INV + 'unequip.ogg', 0, .8, -19), 'gold': (INV + 'gold_pickup.ogg', 0, 1, -19), 'potion': (INV + 'use_potion.ogg', 0, 1, -18),
    'fight': (FIGHT + 'battle_start.ogg', 0, None, -15), 'death': (FIGHT + 'death_enemy.ogg', 0, None, -16), 'fallen': (FIGHT + 'death_player.ogg', 0, None, -14), 'victory': (FIGHT + 'victory.ogg', 0, None, -15),
    # One recording holds several steps: each is cut out, so that they follow the feet.
    'step_grass_1': (STEP + 'step_grass.ogg', 0, .4, -24), 'step_grass_2': (STEP + 'step_grass.ogg', .85, 1.3, -24),
    'step_sand_1': (STEP + 'step_sand.ogg', 0, .5, -25), 'step_sand_2': (STEP + 'step_sand.ogg', .6, 1.05, -25), 'step_sand_3': (STEP + 'step_sand.ogg', 1.2, 1.6, -25),
    'step_stone_1': (STEP + 'step_stone.ogg', 0, .4, -23), 'step_stone_2': (STEP + 'step_stone.ogg', .6, 1, -23),
    'step_dirt_1': ('assets/audio/footsteps/field/step_1.ogg', 0, .35, -24), 'step_dirt_2': ('assets/audio/footsteps/field/step_2.wav', 0, None, -24),
}

def read(path):
    raw = subprocess.run(['ffmpeg', '-v', 'error', '-i', SRC + path, '-ac', '1', '-ar', str(RATE), '-f', 'f32le', '-'], capture_output=True, check=True).stdout
    return array.array('f', raw)

def make(name, path, start, end, loud):
    a = read(path)[int(start * RATE):int(end * RATE) if end else None]
    peak = max(map(abs, a)); first = next(i for i, v in enumerate(a) if abs(v) > peak * .02); last = len(a) - next(i for i, v in enumerate(reversed(a)) if abs(v) > peak * .008)
    a = a[max(0, first - RATE // 500):last]; w = min(RATE // 10, len(a))
    tenth = max(math.sqrt(sum(v * v for v in a[i:i + w]) / w) for i in range(0, max(1, len(a) - w + 1), max(1, w // 2)))
    # Never beyond the full scale: a sharp click stays quieter rather than crackles.
    gain = min(10 ** (loud / 20) / tenth, .89 / max(map(abs, a))); fade_in, fade_out = RATE // 1000, min(RATE // 40, len(a) // 4)
    out = array.array('h', (int(32767 * v * gain * min(1, i / fade_in, (len(a) - 1 - i) / fade_out)) for i, v in enumerate(a)))
    with wave.open(OUT + name + '.wav', 'wb') as f: f.setnchannels(1); f.setsampwidth(2); f.setframerate(RATE); f.writeframes(out.tobytes())
    return {'id': name, 'file': name + '.wav', 'seconds': round(len(a) / RATE, 2), 'source': path, 'loudness': round(20 * math.log10(tenth * gain), 1)}

os.makedirs(OUT, exist_ok=True)
made = [make(n, *s) for n, s in SOUNDS.items()]
json.dump({'id': 'sounds-v1', 'version': 1, 'note': 'Recordings of the old game (apps/frontend/public), made by tools/sound-authoring/make_sounds.py.', 'sounds': made}, open(OUT + 'manifest.json', 'w', encoding='utf-8', newline='\n'), indent=2)
for m in made: print(m['id'], m['seconds'], m['loudness'])
