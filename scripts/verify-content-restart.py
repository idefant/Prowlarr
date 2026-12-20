#!/usr/bin/env python3
"""Isolated synthetic tracker/daemon restart acceptance. Never uses an existing appdata."""
import argparse
import collections
import contextlib
import http.server
import json
import os
from pathlib import Path
import socket
import sqlite3
import subprocess
import tempfile
import threading
import time
import urllib.error
import urllib.parse
import urllib.request

KEY = 'synthetic-only-restart-key-00000001'


def unused_port():
    with socket.socket() as sock:
        sock.bind(('127.0.0.1', 0))
        return sock.getsockname()[1]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--app', type=Path, required=True, help='Built Prowlarr.dll')
    parser.add_argument('--dotnet', type=Path, required=True)
    args = parser.parse_args()
    args.app, args.dotnet = args.app.resolve(), args.dotnet.resolve()
    counts = collections.Counter()
    redirects = []
    class Tracker(http.server.BaseHTTPRequestHandler):
        def log_message(self, *_):
            pass
        def do_GET(self):
            counts[self.path] += 1
            if self.path == '/torrent/123':
                content = '<table id="details"><tr><td>EXCLUDED LABEL</td><td>Saved Rutor description<br>Technical details</td></tr><tr><td>EXCLUDED RELATED</td><td>Neighbor</td></tr></table>'
            elif self.path == '/forum/viewtopic.php?t=123':
                content = '<span id="logged-in-username">Synthetic</span><div id="topic_main"><table><tbody id="post_1"><tr><td class="post_body">Saved RuTracker description<br>Technical details</td></tr></tbody><tbody id="post_2"><tr><td class="post_body">EXCLUDED REPLY</td></tr></tbody></table></div>'
            elif self.path in {'/torrent/999', '/forum/viewtopic.php?t=999'}:
                self.send_response(302); self.send_header('Location', redirects[0]); self.end_headers(); return
            else:
                self.send_response(500); self.end_headers(); return
            self.send_response(200); self.send_header('Content-Type', 'text/html; charset=utf-8'); self.end_headers()
            self.wfile.write(content.encode())
    with tempfile.TemporaryDirectory(prefix='prowlarr-restart-') as tmp:
        data = Path(tmp)
        tracker = http.server.ThreadingHTTPServer(('127.0.0.1', 0), Tracker)
        thread = threading.Thread(target=tracker.serve_forever, daemon=True); thread.start()
        origin = f'http://127.0.0.1:{tracker.server_port}/'
        redirects.append(origin + 'leak-target')
        port = unused_port()
        (data / 'config.xml').write_text(f'<Config><BindAddress>127.0.0.1</BindAddress><Port>{port}</Port><EnableSsl>False</EnableSsl><LaunchBrowser>False</LaunchBrowser><ApiKey>{KEY}</ApiKey><AuthenticationMethod>External</AuthenticationMethod><AuthenticationRequired>Enabled</AuthenticationRequired><LogLevel>info</LogLevel><UpdateAutomatically>False</UpdateAutomatically></Config>')
        definitions = data / 'Definitions' / 'Custom'; definitions.mkdir(parents=True)
        (definitions / 'rutor.yml').write_text(f'''id: rutor
name: Synthetic Rutor
description: Synthetic restart fixture
language: ru-RU
type: public
encoding: UTF-8
links:
  - {origin}
caps:
  categorymappings:
    - {{id: 1, cat: Movies, desc: Movies}}
  modes:
    search: [q]
settings: []
search:
  paths:
    - path: search
  rows:
    selector: tr
  fields:
    title:
      selector: a
    details:
      selector: a
      attribute: href
''')
        env = {k: v for k, v in os.environ.items() if k in {"PATH", "LANG", "LC_ALL"}}
        env.update(HOME=str(data), DOTNET_CLI_HOME=str(data / "dotnet-home"))
        env.update(DOTNET_ROOT=str(args.dotnet.resolve().parent), HTTP_PROXY='http://127.0.0.1:9',
                   HTTPS_PROXY='http://127.0.0.1:9', ALL_PROXY='http://127.0.0.1:9',
                   NO_PROXY='127.0.0.1,localhost', http_proxy='http://127.0.0.1:9',
                   https_proxy='http://127.0.0.1:9', all_proxy='http://127.0.0.1:9', no_proxy='127.0.0.1,localhost')
        opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
        def request(path, key=KEY):
            req = urllib.request.Request(f'http://127.0.0.1:{port}/api/v1/' + path,
                                         headers={'X-Api-Key': key} if key else {})
            try:
                response = opener.open(req, timeout=30)
            except urllib.error.HTTPError as error:
                response = error
            with response:
                return response.status, response.read().decode(), response.headers
        @contextlib.contextmanager
        def daemon():
            with (data / 'daemon.log').open('ab') as log:
                proc = subprocess.Popen([str(args.dotnet), str(args.app), '-nobrowser', '-data=' + str(data)],
                                        cwd=args.app.parent, env=env, stdout=log, stderr=subprocess.STDOUT)
                try:
                    for _ in range(120):
                        if proc.poll() is not None:
                            raise RuntimeError('Isolated daemon exited: ' + (data / 'daemon.log').read_text()[-2500:])
                        try:
                            if request('system/status')[0] == 200:
                                break
                        except (OSError, urllib.error.URLError):
                            pass
                        time.sleep(.25)
                    else:
                        raise RuntimeError('Isolated daemon did not become ready: ' + (data / 'daemon.log').read_text()[-2500:])
                    yield proc.pid
                finally:
                    proc.terminate()
                    try: proc.wait(timeout=15)
                    except subprocess.TimeoutExpired: proc.kill(); proc.wait()
        try:
            with daemon() as initial_pid:
                assert request('search/content?indexerId=1&guid=not-cached&includeContent=true')[0] == 404
            with sqlite3.connect(data / 'prowlarr.db') as db:
                columns = list(db.execute('PRAGMA table_info(Indexers)'))
                for ident, implementation, contract, extra in [
                    (1, 'Cardigann', 'CardigannSettings', {'definitionFile': 'rutor', 'extraFieldData': {}}),
                    (2, 'RuTracker', 'RuTrackerSettings', {'username': 'synthetic', 'password': 'synthetic'})]:
                    values = {'Id': ident, 'Name': 'Synthetic ' + implementation, 'Implementation': implementation,
                              'ConfigContract': contract, 'Settings': json.dumps({'baseUrl': origin, **extra}),
                              'Added': '2026-01-01 00:00:00', 'Enable': 0, 'EnableInteractiveSearch': 0,
                              'Priority': 25, 'AppProfileId': 1, 'Protocol': 1, 'Redirect': 0, 'DownloadClientId': 0}
                    record = {c[1]: values.get(c[1], 0) for c in columns if c[1] in values or c[3] and c[4] is None}
                    db.execute('INSERT INTO Indexers (' + ','.join(record) + ') VALUES (' + ','.join('?' for _ in record) + ')', list(record.values()))
                db.commit()
            saved = [{'indexerId': 1, 'detailsUrl': origin + 'torrent/123'},
                     {'indexerId': 2, 'detailsUrl': origin + 'forum/viewtopic.php?t=123'}]
            (data / 'saved.json').write_text(json.dumps(saved))
            pids = [initial_pid]
            for round_number in range(2):
                with daemon() as pid:
                    pids.append(pid)
                    for reference in json.loads((data / 'saved.json').read_text()):
                        query = urllib.parse.urlencode({**reference, 'includeContent': 'true'})
                        status, body, headers = request('search/content?' + query)
                        assert status == 200, (reference['indexerId'], status, body)
                        text = json.loads(body)
                        assert text['format'] == 'text' and 'Saved ' in text['content'] and 'EXCLUDED' not in text['content']
                        assert headers.get('Cache-Control') == 'no-store'
                        assert request('search/content?' + query, key=None)[0] == 401
                        assert request('search/content?' + urllib.parse.urlencode(reference))[0] == 400
                        for invalid_optin in ['false', '1', 'invalid']:
                            assert request('search/content?' + urllib.parse.urlencode({**reference, 'includeContent': invalid_optin}))[0] == 400
                        assert request('search/content?' + urllib.parse.urlencode({**reference, 'indexerId': 999, 'includeContent': 'true'}))[0] == 404
                        for invalid in [reference['detailsUrl'].replace('127.0.0.1', 'localhost'), origin + 'search', reference['detailsUrl'].replace('123', '999')]:
                            expected = 502 if invalid.endswith('999') else 422
                            assert request('search/content?' + urllib.parse.urlencode({**reference, 'detailsUrl': invalid, 'includeContent': 'true'}))[0] == expected
                        assert request('search/content?' + query + '&guid=mixed')[0] == 400
                    assert request('search/content?indexerId=1&guid=not-cached&includeContent=true')[0] == 404
            assert len(set(pids)) == 3
            assert counts == {'/torrent/123': 2, '/forum/viewtopic.php?t=123': 2,
                              '/torrent/999': 2, '/forum/viewtopic.php?t=999': 2}, counts
            print(json.dumps({'status': 'passed', 'daemon_processes': 3, 'restarts': 2,
                'supported_profiles': ['rutor', 'rutracker'], 'tracker_requests': dict(counts),
                'search_requests': 0, 'redirect_targets_requested': 0, 'synthetic': True}, indent=2))
        finally:
            tracker.shutdown(); tracker.server_close()


if __name__ == '__main__':
    main()
