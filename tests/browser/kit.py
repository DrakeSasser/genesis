"""What every browser test shares: a world to work on, a running Genesis, and a way to say what is right."""

import functools, http.server, os, re, shutil, signal, subprocess, sys, tempfile, threading

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
TEST_WORLD = os.path.join(HERE, 'candlewick')  # Candlewick: 46 articles, for anything that needs a full book
SAMPLE_WORLD = os.path.join(REPO, 'sample-world')  # what a new copy of Genesis starts with
TEMP = os.environ.get('GENESIS_TEST_TEMP') or tempfile.mkdtemp(prefix='genesis-')  # worlds, sites and pictures of this run
os.environ['GENESIS_TEST_TEMP'] = TEMP
U = 'http://localhost:5210'
PLAYER = 'http://127.0.0.1:5210'  # the same Genesis under another name, so the browser keeps what it remembers apart, as it would for a player
WINDOWS = os.name == 'nt'

# Finds buttons that sit on top of an article's words.
OVER = '''() => {
    const bad = []
    for (const a of document.querySelectorAll('main article')) {
        const buttons = [...a.querySelectorAll('.acts button:not(.pen)')].filter(b => getComputedStyle(b.parentElement).opacity !== '0').map(b => b.getBoundingClientRect())
        if (!buttons.length) continue
        for (const el of a.querySelectorAll('p,li,dd,h3,h4,h5')) {
            const words = document.createTreeWalker(el, 4), line = parseFloat(getComputedStyle(el).lineHeight)
            for (let n = words.nextNode(); n; n = words.nextNode()) {
                if (!n.data.trim() || n.parentElement.closest('.acts,.lab')) continue
                const r = document.createRange()
                r.selectNodeContents(n)
                for (const q of r.getClientRects()) {
                    const spare = Math.max(0, q.height - (line || q.height)) / 2  // some fonts reserve more height than the letters use
                    if (buttons.some(b => q.left < b.right - 1 && q.right > b.left + 1 && q.top + spare < b.bottom - 3 && q.bottom - spare > b.top + 3)) bad.push(a.id + ': ' + n.data.slice(0, 30))
                }
            }
        }
    }
    return [...new Set(bad)]
}'''

failed = []


def ok(what, right, saw=''):
    """One check. `saw` is printed when it is wrong."""
    print(('ok   ' if right else 'FAIL ') + what + ('' if right or saw == '' else f'   saw: {str(saw)[:500]}'))
    if not right:
        failed.append(what)


def temp(*path):
    """A path in this run's own folder, with the folders above it made."""
    p = os.path.join(TEMP, *path).replace('\\', '/')
    os.makedirs(os.path.dirname(p), exist_ok=True)
    return p


def world(name, source=TEST_WORLD):
    """A fresh copy of a world, so no test can change the one in the repo."""
    to = temp(name)
    shutil.rmtree(to, ignore_errors=True)
    shutil.copytree(source, to)
    return to


def start(*command, cwd=REPO, env=None, log='server.log'):
    """Starts something that keeps running. `stop` ends it, and whatever it started."""
    out = open(temp(log), 'w', encoding='utf-8')
    more = {} if WINDOWS else {'start_new_session': True}
    return subprocess.Popen(command, cwd=cwd, env=env, stdout=out, stderr=subprocess.STDOUT, **more)


def genesis(world_path, publish=None, references=None, cwd=REPO, env=None, **more):
    """Runs Genesis on a world. Nothing it does can reach your own world, books or site."""
    say = {
        'WorldPath': world_path,
        'PublishPath': publish or temp('publish-' + os.path.basename(world_path)),
        'ReferencesPath': references or temp('references-' + os.path.basename(world_path)),
        'WorldsPath': temp('worlds-' + os.path.basename(world_path)),
        **more,
    }
    return start('dotnet', 'run', '--project', 'src/Genesis.Api', '--', *[x for k, v in say.items() for x in ('--Genesis:' + k, v)], cwd=cwd, env=env)


def stop(process):
    if process is None or process.poll() is not None:
        return
    if WINDOWS:
        subprocess.run(['taskkill', '/F', '/T', '/PID', str(process.pid)], capture_output=True)
    else:
        os.killpg(process.pid, signal.SIGTERM)
    try:
        process.wait(15)
    except subprocess.TimeoutExpired:
        process.kill()


def wrangler():
    """Cloudflare's own tool, the version Genesis uses. It runs here, and never signs in to anything."""
    if os.environ.get('GENESIS_WRANGLER'):
        return [os.environ['GENESIS_WRANGLER']]
    with open(os.path.join(REPO, 'src/Genesis.Api/LiveSite.cs'), encoding='utf-8') as f:
        version = re.search(r'wrangler@[\d.]+', f.read())[0]
    return ['npx.cmd' if WINDOWS else 'npx', '--yes', version]


def site(folder, port):
    """Serves a published site, as Cloudflare would without the comment service."""

    class Quiet(http.server.SimpleHTTPRequestHandler):
        def log_message(self, *_):
            pass

    server = http.server.ThreadingHTTPServer(('127.0.0.1', port), functools.partial(Quiet, directory=folder))
    threading.Thread(target=server.serve_forever, daemon=True).start()
    return server


def files_with(pattern, *folders, skip=None):
    """The files with some text in them, whatever kind of file they are."""
    found = []
    for folder in folders:
        for at, folders_in, files in os.walk(folder):
            folders_in[:] = [d for d in folders_in if d != skip]
            for name in files:
                with open(os.path.join(at, name), 'rb') as f:
                    if re.search(pattern.encode(), f.read()):
                        found.append(os.path.join(at, name))
    return found


def surprises(*errors):
    """What went wrong in a page, leaving out its question about comments, which a site without them answers with 404."""
    return [e for some in errors for e in some if not re.search(r'404 .*/api/g/\w+/comments', e)]


def server_failures():
    """How often the server itself broke. Refusing something ("That group no longer exists.") is not breaking."""
    with open(temp('server.log'), encoding='utf-8', errors='replace') as f:
        return [b[:600] for b in f.read().split('fail:')[1:] if 'InvalidEditException' not in b]


def finish():
    """Ends a test file. The exit code is what run.py and GitHub go by."""
    sys.exit(1 if failed else 0)
