"""Stands in for Cloudflare's tool: "uploading" copies the site to where the real local runtime serves it."""

import sys, shutil, os

a = sys.argv[1:]
T = os.environ['GENESIS_TEST_TEMP']
if a[:2] == ['d1', 'create']:
    print('"database_id": "11111111-2222-3333-4444-555555555555"')
elif a[:2] == ['pages', 'deploy']:
    D = T + '/cdev'
    if os.path.exists(T + '/cfail'):
        print('boom')
        sys.exit(1)
    os.makedirs(D, exist_ok=True)
    t = D + '/site.new'
    shutil.rmtree(t, ignore_errors=True)
    shutil.copytree('site', t)
    if os.path.exists('wrangler.json'):
        shutil.copy('wrangler.json', D + '/wrangler.json')
    for r, _, fs in os.walk(D + '/site'):
        for f in fs:
            p = os.path.join(r, f)
            if not os.path.exists(p.replace(D + '/site', t, 1)):
                os.remove(p)
    shutil.copytree(t, D + '/site', dirs_exist_ok=True)
    shutil.rmtree(t)
    open(T + '/cdeploys', 'a').write('x')
    print('Deployment complete!')
