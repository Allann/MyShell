// Minimal stand-in shell for calculator bridge tests: a real loopback origin that frames the widget.
import { createServer } from 'node:http';
const [port, widget] = process.argv.slice(2);
createServer((request, response) => {
  if (request.url === '/health') { response.end('ok'); return; }
  response.writeHead(200, { 'content-type': 'text/html' });
  response.end(`<!doctype html><title>Stub shell</title><iframe title="Calculator" src="${widget}/"></iframe>`);
}).listen(Number(port), '127.0.0.1');
