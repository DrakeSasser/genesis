"""Runs the browser tests: `python run.py` for all of them, `python run.py dice maps` for some."""

import os
import socket
import subprocess
import sys
import tempfile
import time

HERE = os.path.dirname(os.path.abspath(__file__))
NOT_TESTS = {'run', 'kit', 'map_files', 'cloudflare_api', 'wrangler_stand_in'}
LINUX_AND_MAC_ONLY = {'comments', 'live_site'}  # these start Cloudflare's tool in a way that Windows has not been tried with
LONGEST = 600


def run(name, temp):
    """Runs one file. Returns its lines, and whether all of it was right."""
    env = {**os.environ, 'PYTHONUTF8': '1', 'PYTHONUNBUFFERED': '1', 'PYTHONDONTWRITEBYTECODE': '1', 'GENESIS_TEST_TEMP': temp}
    command = [sys.executable, os.path.join(HERE, name + '.py')]
    try:
        r = subprocess.run(command, env=env, capture_output=True, text=True, encoding='utf-8', errors='replace', timeout=LONGEST)
        out, code = r.stdout + r.stderr, r.returncode
    except subprocess.TimeoutExpired as e:
        out, code = (e.stdout or b'').decode('utf-8', 'replace') + f'\nStopped after {LONGEST} seconds.', 1
    lines = out.splitlines()
    return lines, code == 0 and any(line.startswith('ok   ') for line in lines)


def main():
    asked = [a for a in sys.argv[1:] if a != '--again']
    again = '--again' in sys.argv  # tries a file that fails once more, for slow computers
    every = sorted(f[:-3] for f in os.listdir(HERE) if f.endswith('.py') and f[:-3] not in NOT_TESTS)
    unknown = [n for n in asked if n not in every]
    if unknown:
        sys.exit(f'No test called {", ".join(unknown)}. There are: {", ".join(every)}')
    if in_use():
        sys.exit('Genesis is running. Close it first: the tests start their own on the same address.')
    temp = os.environ.get('GENESIS_TEST_TEMP') or tempfile.mkdtemp(prefix='genesis-')
    bad, checks, files = [], 0, 0
    for name in asked or every:
        print(f'\n{name}', flush=True)
        if os.name == 'nt' and not asked and name in LINUX_AND_MAC_ONLY:
            print('  skipped on Windows. GitHub runs it.')
            continue
        began = time.time()
        lines, good = run(name, os.path.join(temp, name))
        if not good and again:
            print('\n'.join('  ' + line for line in lines if not line.startswith('ok   ')) + '\n  Trying once more.', flush=True)
            lines, good = run(name, os.path.join(temp, name + '-again'))
        right = sum(line.startswith('ok   ') for line in lines)
        checks, files = checks + right, files + 1
        if not good:
            bad.append(name)
            print('\n'.join('  ' + line for line in lines if not line.startswith('ok   ')))
        print(f'  {right} checks right, {time.time() - began:.0f} s' + ('' if good else '  FAILED'), flush=True)
    print(f'\n{checks} checks right in {files} files.' + (f' Failed: {", ".join(bad)}.' if bad else ' All good.'))
    print(f'Pictures and logs: {temp}')
    sys.exit(1 if bad else 0)


def in_use():
    with socket.socket() as s:
        s.settimeout(1)
        return s.connect_ex(('127.0.0.1', 5210)) == 0


if __name__ == '__main__':
    main()
