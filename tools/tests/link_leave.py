#!/usr/bin/env python3
"""One of two linked players leaves in the middle: what happens to the other one, and to the Pokemon of a trade?

  link_leave.py <player folder> --data <data folder> --save <SaveData.bin> --out <folder> [--wrap <command>] [filter ...]

Linux, with gamescope (headless), xdotool and gcc. <player folder> holds Lustre or Lustre.sh; the data folder holds the game's, Luminescent's
and optionally the National Dex's .lustre files; the save starts at home in Twinleaf Town with one Pokemon.

A case is <host|guest: who stays>.<battle|trade>.<moment>.<way>; a filter is a regular expression, and all of them must fit.
  battle: team (choosing it), comm ("Communicating", the other still chooses), anim (a move plays), faint (the next Pokemon is chosen), last (last turn)
  trade:  before (a Pokemon is offered), confirmed, save (its own game writes the trade), scene
  ways:   menu (leaves the session, its game goes on), close (the window's X), kill, cut (both ways silent, as a pulled cable)
The one who stays is one game for all cases of a role: each time it must be told, be back in the field, walk, save, and be joined again. The
one who leaves is started anew for every case. After a trade each of the two Pokemon must exist once, seen after the one who left is back.
Exit code 0: every case passed. Results: <out>/results.txt (cases that passed there are not run again), logs and pictures beside it."""
import argparse, ctypes, os, re, shlex, shutil, signal, subprocess, sys, time
from pathlib import Path

MOMENTS = {'battle': ['team', 'comm', 'anim', 'faint', 'last'], 'trade': ['before', 'confirmed', 'save', 'scene']}
WAYS = ['menu', 'close', 'kill', 'cut']
PORT = 7801
STAYS, LEAVES = 58, 37                     # the two Pokemon of the trades: neither evolves by a trade
BOOT = 'waitscene Title 200\nwait 4\nrepeat 3 A 3\nwaitscene Field 120\nwaitidle 120\nrandomencounters off\n'
PROBE = 'wait 8\nassert partymon 2 0\n'    # it says which one is there; by then a trade left open by the case before is settled
QUIET = {'PULSE_SERVER': 'unix:/nonexistent/pulse', 'PIPEWIRE_REMOTE': '/nonexistent/pipewire-0'}
CUT = r'''
#define _GNU_SOURCE
#include <dlfcn.h>
#include <stdlib.h>
#include <sys/socket.h>
#include <unistd.h>
/* While the file $CUTFILE exists, every UDP packet this program sends is lost without an error. */
static int cut(int fd){int t=0;socklen_t n=sizeof t;const char*f=getenv("CUTFILE");struct sockaddr_storage a;socklen_t l=sizeof a;
 if(!f||access(f,F_OK)||getsockopt(fd,SOL_SOCKET,SO_TYPE,&t,&n)||t!=SOCK_DGRAM||getsockname(fd,(void*)&a,&l))return 0;return a.ss_family==AF_INET||a.ss_family==AF_INET6;}
static size_t size(const struct msghdr*m){size_t s=0;for(size_t i=0;i<m->msg_iovlen;i++)s+=m->msg_iov[i].iov_len;return s;}
ssize_t sendto(int fd,const void*b,size_t n,int f,const struct sockaddr*a,socklen_t l){ssize_t(*o)(int,const void*,size_t,int,const struct sockaddr*,socklen_t)=dlsym(RTLD_NEXT,"sendto");return cut(fd)?(ssize_t)n:o(fd,b,n,f,a,l);}
ssize_t sendmsg(int fd,const struct msghdr*m,int f){ssize_t(*o)(int,const struct msghdr*,int)=dlsym(RTLD_NEXT,"sendmsg");return cut(fd)?(ssize_t)size(m):o(fd,m,f);}
int sendmmsg(int fd,struct mmsghdr*v,unsigned n,int f){int(*o)(int,struct mmsghdr*,unsigned,int)=dlsym(RTLD_NEXT,"sendmmsg");if(!cut(fd))return o(fd,v,n,f);for(unsigned i=0;i<n;i++)v[i].msg_len=size(&v[i].msg_hdr);return n;}
'''


def stay(role, kind, cases, code):
    """The whole script of the one who stays."""
    t = BOOT + ('givepoke 151 100\npartyswap 1 last\nsetmoves 1 94 45\n' if kind == 'battle' else f'givepoke {STAYS} 30\nsave 30\n')
    if role == 'host':
        t += f'mphost {PORT} code={code}\n'
    for i, (moment, way) in enumerate(cases):
        n = f's{i}'
        t += f'shot {n}_ready\n'
        if role == 'host':
            t += ('mpwait prompt timeout=400\nmpanswer allow\n' if i == 0 else '') + 'mpwait members 2 timeout=400\n'
        else:
            t += f'mpjoin {code}{i} timeout=400\nmpwait joined timeout=120\n'
        t += 'mpwait avatars 1 timeout=120\nwaitidle 60\nwait 3\n' + PROBE*(kind == 'trade')
        if moment == 'settle':
            t += 'wait 2\n'
            break
        t += (f'mpinvite {kind}' + ' single'*(kind == 'battle') + '\n') if role == 'host' else 'mpwait invite timeout=120\nmpreply yes\n'
        if kind == 'battle':
            t += 'mpwait battlestep Matching timeout=120\n'
            if moment != 'team':
                t += 'mpwait battlestep Battle press=A timeout=300\nmega moves 240\npress A\n'
            t += f'wait 6\nshot {n}_moment\n' + (f'waittext interrupted timeout=75\nshot {n}_msg\n' if moment != 'team' else '')
            t += f'mpwait battlestep None press=A timeout=120\nshot {n}_after\nwait 1.5\nshot {n}_told\nadvance 60\n'
        else:
            t += 'mpwait tradephase PlayerSelecting timeout=90\nmptrade pick party 1\nmpwait tradephase OtherPokeConfirm timeout=60\n'
            if moment != 'before':
                t += 'mptrade agree\nmpwait tradephase LastConfirm timeout=60\n'
            t += f'shot {n}_moment\nwait {40 if way == "cut" else 5}\nshot {n}_msg\nadvance 150\nmpwait notrade timeout=30\nshot {n}_after\nadvance 60\n'
        t += 'mpwait members 1 timeout=90\n' if role == 'host' else 'mpwait ended timeout=90\n'
        t += f'waitidle 60\nshot {n}_field\ngoto 7 9 20\ngoto 6 8 20\nsave 30\nassert idle yes\nwhere\n'
    return t + 'quit\n'


def leave(role, kind, i, moment, way, code):
    """The script of the one who leaves, for one case (role: the other one's)."""
    n = f'x{i}'
    t = BOOT
    if kind == 'battle':
        t += 'givepoke 129 5\npartyswap 1 last\n'*(moment != 'last')
    elif i == 0:
        t += f'givepoke {LEAVES} 30\nsave 30\n'
    if role == 'guest':
        t += f'mphost {PORT} code={code}{i}.new\nshot {n}_hosting\n' + 'mpwait prompt timeout=300\nmpanswer allow\n'*(i == 0) + 'mpwait members 2 timeout=300\n'
    else:
        t += f'mpjoin {code} timeout=300\nmpwait joined timeout=120\n'
    t += 'mpwait avatars 1 timeout=120\nwaitidle 60\nwait 3\n' + PROBE*(kind == 'trade')
    if moment == 'settle':
        return t + f'save 30\nshot {n}_go\nwait 4\nquit\n'
    t += 'mpwait invite timeout=120\nmpreply yes\n' if role == 'host' else f'mpinvite {kind}' + ' single'*(kind == 'battle') + '\n'
    if kind == 'battle':
        t += 'mpwait battlestep Matching timeout=120\n' + ('wait 5\n' if moment == 'team' else 'mpwait battlestep Battle press=A timeout=300\nmega moves 240\n')
        t += {'team': '', 'comm': 'wait 8\n', 'anim': 'press A\nwait 3.5\n', 'faint': 'press A\nwait 14\n', 'last': 'press A\nwait 9\n'}[moment]
    else:
        t += 'mpwait tradephase PlayerSelecting timeout=60\nmptrade pick party 1\nmpwait tradephase OtherPokeConfirm timeout=60\n'
        if moment != 'before':
            t += 'mptrade agree\nmpwait tradephase LastConfirm timeout=60\nmptrade confirm\n'
        if moment == 'scene':
            t += 'wait 16\n'
    t += f'shot {n}_go\n' + 'mpleave\n'*(way == 'menu')
    if way in ('menu', 'cut'):             # its own game goes on: it must find back as well
        t += 'mpwait battlestep None press=A timeout=150\n' if kind == 'battle' else f'wait {40 if way == "cut" else 5}\nadvance 150\nmpwait notrade timeout=30\n'
        t += f'wait 1.5\nshot {n}_told\nadvance 60\nwaitidle 60\nshot {n}_field\nwhere\n' + 'save 30\n'*(kind == 'trade')
    else:
        t += 'wait 120\n'
    return t + 'quit\n'


def processes(text):
    found = []
    for f in Path('/proc').glob('[0-9]*/cmdline'):
        try:
            if os.fsencode(str(text)) in f.read_bytes() and int(f.parent.name) != os.getpid():
                found.append(int(f.parent.name))
        except OSError:
            pass
    return found


def games(home):
    return [p for p in processes(home) if b'Lustre.x86_64' in Path(f'/proc/{p}/cmdline').read_bytes().split(b'\0')[0]]


def stop(folder):
    for sig in (signal.SIGTERM, signal.SIGKILL):
        for p in processes(folder):
            try:
                os.kill(p, sig)
            except OSError:
                pass
        time.sleep(3 if sig == signal.SIGTERM else .5)


def close_window(pid):
    """What a window manager sends when the X is clicked."""
    d = re.search(rb'(?:^|\0)DISPLAY=([^\0]+)', Path(f'/proc/{pid}/environ').read_bytes())
    if not d:
        return
    found = subprocess.run(['xdotool', 'search', '--name', '^Lustre$'], env=dict(os.environ, DISPLAY=d[1].decode()), capture_output=True, text=True).stdout.split()

    class Message(ctypes.Structure):
        _fields_ = [('type', ctypes.c_int), ('serial', ctypes.c_ulong), ('send_event', ctypes.c_int), ('display', ctypes.c_void_p), ('window', ctypes.c_ulong),
                    ('message_type', ctypes.c_ulong), ('format', ctypes.c_int), ('l', ctypes.c_long*5), ('pad', ctypes.c_long*24)]
    x = ctypes.CDLL('libX11.so.6')
    x.XOpenDisplay.restype = ctypes.c_void_p
    x.XInternAtom.argtypes, x.XInternAtom.restype = [ctypes.c_void_p, ctypes.c_char_p, ctypes.c_int], ctypes.c_ulong
    x.XSendEvent.argtypes = [ctypes.c_void_p, ctypes.c_ulong, ctypes.c_int, ctypes.c_long, ctypes.c_void_p]
    x.XSync.argtypes = x.XCloseDisplay.argtypes = [ctypes.c_void_p]
    x.XSync.argtypes = [ctypes.c_void_p, ctypes.c_int]
    display = x.XOpenDisplay(d[1])
    for w in found:
        e = Message(type=33, send_event=1, display=display, window=int(w), message_type=x.XInternAtom(display, b'WM_PROTOCOLS', 0), format=32)
        e.l[0] = x.XInternAtom(display, b'WM_DELETE_WINDOW', 0)
        x.XSendEvent(display, int(w), 0, 0, ctypes.byref(e))
    x.XSync(display, 0)
    x.XCloseDisplay(display)


def read(f):
    return f.read_text(errors='replace') if f.exists() else ''


def failures(text):
    return [line[:150] for line in re.findall(r'\[PcTest\] FAIL (.*)', text) if 'is species 0' not in line]


def session(a, role, kind, cases):
    """All cases of one role and kind: one game that stays, and one after another that leaves."""
    base = a.out/f'{role}-{kind}'
    if base.exists():
        base.rename(base.with_name(base.name + time.strftime('.before%H%M%S')))
    base.mkdir(parents=True)
    code, cut, results = base/'code', base/'cut', a.out/'results.txt'
    cases = cases + [('settle', '')]*(kind == 'trade')
    launcher = next(a.player/n for n in ('Lustre', 'Lustre.sh') if (a.player/n).is_file())
    for who in ('stays', 'leaves'):
        saves = base/who/'saves/Luminescent Platinum'
        saves.mkdir(parents=True)
        (base/who/'t').mkdir()
        (base/who/'config').mkdir()
        for n in ('SaveData.bin', 'Backup.bin'):
            shutil.copyfile(a.save, saves/n)
        (base/who/'settings.ini').write_text('fps=30\nvsync=0\nmute=1\nstart_menu=0\n')

    def begin(who, text, name):
        home, log, (w, h) = base/who, base/(name + '.log'), (1280, 720) if who == 'stays' else (640, 360)
        script = home/'t'/(name + '.txt')
        script.write_text(text)
        e = dict(os.environ, **QUIET, **{'XDG_' + 'CONFIG_HOME': str(home/'config')}, LD_PRELOAD=str(a.out/'cut.so'), CUTFILE=str(cut))      # (in two parts: port_check takes the whole word for a game text)
        e.pop('WAYLAND_DISPLAY', None)
        args = ['gamescope', '--backend', 'headless', '-W', w, '-H', h, '-w', w, '-h', h, '--', launcher, '-screen-fullscreen', 0, '-screen-width', w, '-screen-height', h,
                '-logFile', log, '--user-dir', home, '--data', a.data, '--game', 'luminescent', '-pcinput', script]
        return subprocess.Popen(list(map(str, args)), env=e, stdout=open(base/(name + '.console.log'), 'w'), stderr=subprocess.STDOUT), log

    staying, slog = begin('stays', stay(role, kind, cases, code), 'stays')
    shots, xshots, lines = base/'stays/t', base/'leaves/t', []

    def wait(done, seconds):
        end = time.time() + seconds
        while not done() and time.time() < end and staying.poll() is None:
            time.sleep(.1)
        return done()

    for i, (moment, way) in enumerate(cases):
        case, notes = f'{role}.{kind}.{moment}.{way}', []
        if not wait((shots/f's{i}_ready.png').exists, 420):
            lines.append((case, False, 'the one who stays never got ready'))
            break
        seen = len(read(slog))
        leaving, xlog = begin('leaves', leave(role, kind, i, moment, way, code), f'x{i}')
        if role == 'guest' and wait((xshots/f'x{i}_hosting.png').exists, 200):
            (base/f'code{i}.new').rename(base/f'code{i}')
        # (save: the moment its own game has taken the Pokemon in and starts to write)
        came = wait(lambda: '[MpTrade] gave ' in read(xlog), 400) if moment == 'save' else wait((xshots/f'x{i}_go.png').exists, 500)
        begun = time.time()
        if not came:
            notes.append('the moment never came')
        for p in games(base/'leaves') if way in ('close', 'kill') else ():
            close_window(p) if way == 'close' else os.kill(p, signal.SIGKILL)
        if way == 'cut':
            cut.write_text('cut')
        wait((shots/f's{i}_after.png').exists, 170)
        took = round(time.time() - begun)
        back = wait((shots/f's{i}_field.png').exists, 200)
        if way == 'cut':
            wait(lambda: 'script finished' in read(xlog), 240)
            cut.rename(base/f'cut{i}.over')
        try:
            leaving.wait(60)
            stuck = []
        except subprocess.TimeoutExpired:
            stuck = ['the one who left did not end and had to be stopped']
            stop(base/'leaves')
        if moment == 'settle':
            break
        wait(lambda: (shots/f's{i + 1}_ready.png').exists() or 'script finished' in read(slog), 90)
        part = read(slog)[seen:]
        bad = failures(part) + re.findall(r'\n([A-Za-z.]*Exception: [^\n]{0,80})', part) + stuck
        if way in ('menu', 'cut'):         # (its game went on: it must have come back to the field as well)
            bad += ['who left: ' + x for x in failures(read(xlog))] + ['the one who left did not come back to the field']*(not (xshots/f'x{i}_field.png').exists())
        lines.append((case, came and back and not bad, '; '.join([f'over after {took} s', *notes, *bad[:4]])))
        print(time.strftime('%T'), *lines[-1], flush=True)
        if staying.poll() is not None or not back:
            break
    try:
        staying.wait(40)
    except subprocess.TimeoutExpired:
        stop(base)
    if kind == 'trade':                    # what each holds before case i and after it (when the one who left has joined again)
        holds = lambda t: [int(v) for v in re.findall(r'party slot 2 is species 0 \(got (\d+)\)', t)]
        a_has = holds(read(slog)) + [None]*len(cases)
        b_has = [(holds(read(base/f'x{i}.log')) or [None])[0] for i in range(len(cases))]
        for i, (case, good, text) in enumerate(lines):
            whole = i + 1 < len(b_has) and {a_has[i + 1], b_has[i + 1]} == {STAYS, LEAVES}
            now = ('traded' if a_has[i] != a_has[i + 1] else 'not traded') if whole else 'LOST OR DOUBLED: %s and %s' % (a_has[i + 1], b_has[i + 1] if i + 1 < len(b_has) else None)
            lines[i] = (case, good and whole, now + '; ' + text)
    with open(results, 'a') as f:
        f.writelines(f'{case} {"OK" if good else "FAILED"} {text}\n' for case, good, text in lines)


def main():
    q = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    q.add_argument('player', type=Path)
    q.add_argument('--data', type=Path, required=True)
    q.add_argument('--save', type=Path, required=True)
    q.add_argument('--out', type=Path, required=True)
    q.add_argument('--wrap', default='', help='a command each session is started through (a lock, a test slot)')
    q.add_argument('--session', nargs=3, help=argparse.SUPPRESS)
    q.add_argument('filter', nargs='*')
    a = q.parse_args()
    a.player, a.data, a.save, a.out = (p.resolve() for p in (a.player, a.data, a.save, a.out))
    if a.session:
        role, kind, cases = a.session
        return session(a, role, kind, [tuple(c.split('.')) for c in cases.split(',')])
    a.out.mkdir(parents=True, exist_ok=True)
    (a.out/'cut.c').write_text(CUT)
    subprocess.run(['gcc', '-shared', '-fPIC', '-o', str(a.out/'cut.so'), str(a.out/'cut.c'), '-ldl'], check=True)
    results, open_cases = a.out/'results.txt', []
    for kind in MOMENTS:
        for role in ('host', 'guest'):
            # (no save.menu: no menu can be opened while a trade is written)
            every = [f'{m}.{w}' for m in MOMENTS[kind] for w in WAYS if (m, w) != ('save', 'menu') and all(re.search(f, f'{role}.{kind}.{m}.{w}') for f in a.filter)]
            passed = lambda: {line.split()[0] for line in read(results).splitlines() if line.split()[1] == 'OK'}
            todo = [c for c in every if f'{role}.{kind}.{c}' not in passed()]
            while todo:                    # (a case that breaks the one who stays ends the session: the rest gets a new one)
                subprocess.run([*shlex.split(a.wrap), sys.executable, str(Path(__file__).resolve()), str(a.player), '--data', str(a.data), '--save', str(a.save),
                                '--out', str(a.out), '--session', role, kind, ','.join(todo)])
                tried = {line.split()[0] for line in read(results).splitlines()}
                rest = [c for c in todo if f'{role}.{kind}.{c}' not in tried]
                if rest == todo:
                    break
                todo = rest
            open_cases += [f'{role}.{kind}.{c}' for c in every if f'{role}.{kind}.{c}' not in passed()]
    print('not passed: ' + ', '.join(open_cases) if open_cases else 'all passed')
    return 1 if open_cases else 0


if __name__ == '__main__':
    sys.exit(main())
