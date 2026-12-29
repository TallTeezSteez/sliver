# Pretends to be GitHub's release pages. Folder and port come from the command line: `version` and `mode` (ok, down, half) are files in the folder, `file` is the program.
import http.server,sys
D,PORT=sys.argv[1],int(sys.argv[2])
class H(http.server.BaseHTTPRequestHandler):
    def do_GET(s):
        mode=open(D+'/mode').read().strip(); v=open(D+'/version').read().strip()
        open(D+'/asked','a').write(s.path+' | '+str(s.headers.get('User-Agent'))+'\n')
        if mode=='down': s.send_response(503); s.end_headers(); return
        if s.path=='/latest': s.send_response(302); s.send_header('Location','http://127.0.0.1:%d/tag/v'%PORT+v); s.send_header('Content-Length','0'); s.end_headers(); return
        if s.path=='/download/v%s/Sliver.new.exe'%v:
            s.send_response(302); s.send_header('Location','/file'); s.send_header('Content-Length','0'); s.end_headers(); return
        if s.path=='/file':
            b=open(D+'/file','rb').read(); s.send_response(200); s.send_header('Content-Length',str(len(b))); s.end_headers(); s.wfile.write(b[:50000] if mode=='half' else b); return
        s.send_response(404); s.end_headers()
    def log_message(s,*a): pass
http.server.ThreadingHTTPServer(('127.0.0.1',PORT),H).serve_forever()
