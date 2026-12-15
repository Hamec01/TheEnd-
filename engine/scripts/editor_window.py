"""Drives the real editor window through window messages and UI Automation of its own process only: never the user's mouse, keyboard or other windows."""
import atexit, ctypes, ctypes.wintypes, json, subprocess, time
from pathlib import Path

user32 = ctypes.windll.user32
user32.GetWindowThreadProcessId.argtypes = [ctypes.c_void_p, ctypes.POINTER(ctypes.c_ulong)]
user32.PostMessageW.argtypes = [ctypes.c_void_p, ctypes.c_uint, ctypes.c_size_t, ctypes.c_ssize_t]
user32.IsWindowVisible.argtypes = [ctypes.c_void_p]
user32.GetClientRect.argtypes = [ctypes.c_void_p, ctypes.POINTER(ctypes.wintypes.RECT)]
user32.GetClassNameW.argtypes = [ctypes.c_void_p, ctypes.c_wchar_p, ctypes.c_int]
user32.GetWindowTextW.argtypes = [ctypes.c_void_p, ctypes.c_wchar_p, ctypes.c_int]
ENUM = ctypes.WINFUNCTYPE(ctypes.c_bool, ctypes.c_void_p, ctypes.c_void_p)


def top_windows(process):
    tops = []
    def on_top(hwnd, _):
        owner = ctypes.c_ulong()
        user32.GetWindowThreadProcessId(hwnd, ctypes.byref(owner))
        if owner.value == process and user32.IsWindowVisible(hwnd): tops.append(hwnd)
        return True
    user32.EnumWindows(ENUM(on_top), None)
    return tops


def title(process):
    for hwnd in top_windows(process):
        text = ctypes.create_unicode_buffer(300)
        user32.GetWindowTextW(hwnd, text, 300)
        if text.value: return text.value
    return ''


def viewport(process):
    """The map is the large visible Static child of the editor window."""
    found = []
    def on_child(hwnd, _):
        rect, name = ctypes.wintypes.RECT(), ctypes.create_unicode_buffer(128)
        user32.GetClientRect(hwnd, ctypes.byref(rect)); user32.GetClassNameW(hwnd, name, 128)
        if name.value == 'Static' and rect.right > 600 and rect.bottom > 400 and user32.IsWindowVisible(hwnd): found.append(hwnd)
        return True
    for top in top_windows(process): user32.EnumChildWindows(top, ENUM(on_child), None)
    return found[0] if found else None


def size(hwnd):
    rect = ctypes.wintypes.RECT()
    user32.GetClientRect(hwnd, ctypes.byref(rect))
    return rect.right, rect.bottom


def click(hwnd, x, y):
    spot = (y << 16) | x
    user32.PostMessageW(hwnd, 0x0200, 0, spot); time.sleep(.2)
    user32.PostMessageW(hwnd, 0x0201, 1, spot); time.sleep(.05)
    user32.PostMessageW(hwnd, 0x0202, 0, spot); time.sleep(.7)


def right_click(hwnd, x, y):
    spot = (y << 16) | x
    user32.PostMessageW(hwnd, 0x0200, 0, spot); time.sleep(.1)
    user32.PostMessageW(hwnd, 0x0204, 2, spot); time.sleep(.05)
    user32.PostMessageW(hwnd, 0x0205, 0, spot); time.sleep(.2)


def repaint_request(hwnd):
    """What Windows does when something uncovers the window: asks it to paint itself."""
    user32.InvalidateRect.argtypes = [ctypes.c_void_p, ctypes.c_void_p, ctypes.c_bool]
    user32.UpdateWindow.argtypes = [ctypes.c_void_p]
    user32.InvalidateRect(hwnd, None, True)
    user32.UpdateWindow(hwnd)


def pixel(hwnd, x, y):
    """Colour painted into this window, as 0xBBGGRR. The system "static" background reads as light grey."""
    user32.GetDC.argtypes = [ctypes.c_void_p]; user32.GetDC.restype = ctypes.c_void_p
    user32.ReleaseDC.argtypes = [ctypes.c_void_p, ctypes.c_void_p]
    gdi = ctypes.windll.gdi32
    gdi.GetPixel.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.c_int]; gdi.GetPixel.restype = ctypes.c_uint32
    dc = user32.GetDC(hwnd)
    color = gdi.GetPixel(dc, x, y)
    user32.ReleaseDC(hwnd, dc)
    return color


def key(hwnd, code):
    user32.PostMessageW(hwnd, 0x0100, code, 0)


_helper = None


def _ui_helper():
    """One PowerShell for the whole run: starting a new one for every button took longer than the press itself."""
    global _helper
    if _helper is None or _helper.poll() is not None:
        script = Path(__file__).with_name('ui-control-server.ps1')
        _helper = subprocess.Popen(['powershell', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', str(script)], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                   stderr=subprocess.DEVNULL, creationflags=subprocess.CREATE_NO_WINDOW)
        atexit.register(_helper.kill)
    return _helper


def control(process, name, action='invoke', value=None):
    helper = _ui_helper()
    request = {'EditorPid': process, 'Name': name, 'Do': action}
    if value is not None: request['Value'] = value
    helper.stdin.write(json.dumps(request).encode('ascii') + b'\n'); helper.stdin.flush()
    answer = helper.stdout.readline()
    if not answer: raise RuntimeError(f'ui-control-server stopped on {action} {name}')
    return json.loads(answer.decode('utf-8').lstrip('\ufeff'))['answer']


def main_size(process):
    """Client size of the editor's main window: the largest top window of the process."""
    return max((size(hwnd) for hwnd in top_windows(process)), key=lambda s: s[0] * s[1])


def game_panel(process, view, timeout=30):
    """The game fills the window; Tab brings its panel, as a player would. True once the panel answers."""
    end = time.time() + timeout
    while time.time() < end:
        state = control(process, 'Сохранить игру', 'enabled')
        if state == 'true': return True
        if state == 'not-found': key(view, 0x09); time.sleep(.5)
        else: time.sleep(.25)
    return False


def capture(process, path, popup=False):
    """Picture of this editor window only, by process id; never the desktop. The MonoGame map stays blank in it, panels are the point."""
    gdi = ctypes.windll.gdi32
    gdi.CreateCompatibleDC.argtypes = [ctypes.c_void_p]; gdi.CreateCompatibleDC.restype = ctypes.c_void_p
    gdi.SelectObject.argtypes = [ctypes.c_void_p, ctypes.c_void_p]; gdi.DeleteObject.argtypes = [ctypes.c_void_p]; gdi.DeleteDC.argtypes = [ctypes.c_void_p]
    gdi.CreateDIBSection.argtypes = [ctypes.c_void_p, ctypes.c_void_p, ctypes.c_uint, ctypes.POINTER(ctypes.c_void_p), ctypes.c_void_p, ctypes.c_uint]; gdi.CreateDIBSection.restype = ctypes.c_void_p
    user32.GetWindowRect.argtypes = [ctypes.c_void_p, ctypes.POINTER(ctypes.wintypes.RECT)]
    user32.PrintWindow.argtypes = [ctypes.c_void_p, ctypes.c_void_p, ctypes.c_uint]
    # A popup is a top window of the process too; the main window is the largest one.
    def area(window):
        rect = ctypes.wintypes.RECT(); user32.GetWindowRect.argtypes = [ctypes.c_void_p, ctypes.POINTER(ctypes.wintypes.RECT)]; user32.GetWindowRect(window, ctypes.byref(rect))
        return (rect.right - rect.left) * (rect.bottom - rect.top)
    windows = sorted(top_windows(process), key=area)
    hwnd = windows[0] if popup else windows[-1]
    rect = ctypes.wintypes.RECT(); user32.GetWindowRect(hwnd, ctypes.byref(rect))
    width, height = rect.right - rect.left, rect.bottom - rect.top
    header = (ctypes.c_uint32 * 10)(40, width, -height & 0xFFFFFFFF, 32 << 16 | 1, 0, 0, 0, 0, 0, 0)
    bits = ctypes.c_void_p()
    dc = gdi.CreateCompatibleDC(None)
    bitmap = gdi.CreateDIBSection(dc, header, 0, ctypes.byref(bits), None, 0)
    gdi.SelectObject(dc, bitmap)
    user32.PrintWindow(hwnd, dc, 2)
    data = ctypes.string_at(bits, width * height * 4)
    gdi.DeleteObject(bitmap); gdi.DeleteDC(dc)
    size = 54 + len(data)
    bmp = b'BM' + size.to_bytes(4, 'little') + b'\0\0\0\0' + (54).to_bytes(4, 'little') + (40).to_bytes(4, 'little') + width.to_bytes(4, 'little') + (-height & 0xFFFFFFFF).to_bytes(4, 'little') + (1).to_bytes(2, 'little') + (32).to_bytes(2, 'little') + bytes(24)
    Path(path).write_bytes(bmp + data)
