"""Stands in for Cloudflare itself: it takes an upload, remembers it, and can pretend to be down or signed out."""

import http.server
import json
import threading
import time
import base64


class S(http.server.BaseHTTPRequestHandler):
    log = []
    files = {}
    mode = 'ok'
    deploys = 0

    def rep(s, o, c=200):
        b = json.dumps(o).encode()
        s.send_response(c)
        s.send_header('content-type', 'application/json')
        s.send_header('content-length', str(len(b)))
        s.end_headers()
        s.wfile.write(b)

    def h(s):
        n = int(s.headers.get('content-length') or 0)
        body = s.rfile.read(n) if n else b''
        p = s.path.split('?')[0]
        S.log.append(s.command + ' ' + p)
        ok = lambda r: s.rep(dict(success=True, errors=[], messages=[], result=r))
        if S.mode == 'down':
            return s.rep(dict(success=False, errors=[dict(code=1, message='boom')], messages=[], result=None), 503)
        if S.mode == 'auth':
            return s.rep(dict(success=False, errors=[dict(code=10000, message='Authentication error')], messages=[], result=None), 403)
        if p.endswith('/upload-token'):
            t = (
                '.'.join(
                    base64.urlsafe_b64encode(json.dumps(x).encode()).decode().rstrip('=')
                    for x in ({'alg': 'none'}, {'exp': int(time.time()) + 3600, 'max_file_count_allowed': 20000})
                )
                + '.x'
            )
            return ok(dict(jwt=t))
        if p.endswith('/check-missing'):
            return ok([h for h in json.loads(body)['hashes'] if h not in S.files])
        if p.endswith('/assets/upload'):
            for f in json.loads(body):
                S.files[f['key']] = base64.b64decode(f['value'])
            return ok(None)
        if p.endswith('/upsert-hashes'):
            return ok(None)
        if p.endswith('/deployments') and s.command == 'POST':
            m = body.split(b'name="manifest"')[1].split(b'\r\n\r\n', 1)[1].split(b'\r\n--')[0]
            S.site = {k: v for k, v in json.loads(m).items()}
            S.headers = b'X-Robots-Tag' in body
            S.worker = b'comment' in body and b'_worker' in body
            S.routes = b'/api/*' in body
            S.raw = body
            S.deploys += 1
            S.branch = b'name="branch"\r\n\r\nmain' in body
            return ok(dict(id='abc12345', url='https://abc12345.my-world-7xk.pages.dev', environment='production', latest_stage=dict(name='deploy', status='success'), aliases=[]))
        if '/deployments/' in p:
            return ok(dict(id='abc12345', url='https://abc12345.my-world-7xk.pages.dev', latest_stage=dict(name='deploy', status='success')))
        if '/pages/projects/' in p:
            if S.mode == 'gone':
                return s.rep(
                    dict(
                        success=False,
                        errors=[dict(code=8000007, message='Project not found. The specified project name does not match any of your existing projects.')],
                        messages=[],
                        result=None,
                    ),
                    404,
                )
            return ok(dict(name='my-world', subdomain='my-world-7xk.pages.dev', production_branch='main', deployment_configs=dict(production={}, preview={}), domains=[]))
        if '/d1/database' in p:
            d = dict(uuid='11111111-2222-3333-4444-555555555555', name='my-world-comments', version='production')
            if s.command == 'POST' and getattr(S, 'made', 0):
                return s.rep(dict(success=False, errors=[dict(code=7502, message='database with name already exists')], messages=[], result=None), 400)
            if s.command == 'POST':
                S.made = 1
                return ok(d)
            return s.rep(dict(success=True, errors=[], messages=[], result=d if p.count('/') > 5 else [d], result_info=dict(count=1, page=1, per_page=10, total_count=1)))
        return ok([] if s.command == 'GET' else None)

    do_GET = do_POST = do_PUT = do_PATCH = h

    def log_message(s, *a):
        pass


def start(port=8787):
    v = http.server.ThreadingHTTPServer(('127.0.0.1', port), S)
    threading.Thread(target=v.serve_forever, daemon=True).start()
    return S
