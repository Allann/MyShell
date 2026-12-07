// PROTOTYPE — throwaway fake media player. Speaks the shell→presentation bridge protocol (version 1) by hand.
const tracks = ['Low Orbit', 'Signal Path', 'Glass Harbour', 'Late Platform'];
let playing = false, track = 0, seconds = 0;
const $ = id => document.getElementById(id);
const bars = [...document.querySelectorAll('#bars i')];

function render() {
  $('toggle').textContent = playing ? '❚❚ Pause' : '▶ Play';
  $('track').textContent = `Track ${track + 1} · ${tracks[track]}`;
  $('clock').textContent = `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`;
}
function toggle() { playing = !playing; render(); }
function next() { track = (track + 1) % tracks.length; seconds = 0; render(); }

$('toggle').addEventListener('click', toggle);
setInterval(() => { if (playing) { seconds++; render(); } }, 1000);
setInterval(() => bars.forEach(bar => { bar.style.height = playing ? `${4 + Math.random() * 22}px` : '4px'; }), 160);

// srcdoc frames report location.origin as "null"; self.origin is the inherited shell origin.
const commands = { 'play-pause': toggle, next };
window.addEventListener('message', event => {
  const data = event.data;
  if (event.source !== parent || event.origin !== self.origin || data?.type !== 'command' || data.protocolVersion !== 1) return;
  const action = commands[data.commandId];
  if (action) action();
  parent.postMessage({ type: 'command-ack', protocolVersion: 1, commandId: data.commandId, requestId: data.requestId, status: action ? 'completed' : 'rejected' }, self.origin);
});
render();
