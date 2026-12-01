/* ===================== Geometría (coordenadas de la vista superior de la maqueta) ===================== */
const BAYS = [
  { id: 'A1', x0: 42,  x1: 208, cx: 120, lx: 143 },  // lx se recorre a la derecha para no chocar con el cartel
  { id: 'A2', x0: 208, x1: 384, cx: 296, lx: 296 },
  { id: 'A3', x0: 384, x1: 560, cx: 472, lx: 472 },
  { id: 'A4', x0: 560, x1: 725, cx: 648, lx: 648 },
];
const LIGHTS = [
  { id: 'izq', cx: 82,  cy: 445 },
  { id: 'der', cx: 686, cy: 445 },
];
const UMBRAL_LUZ = 30;          // % de luz ambiente bajo el cual los faros automáticos se encienden
const TIMEOUT_MAQUETA = 10000;  // ms antes de dar una acción por vencida
const MIN = 60000;

/* ===================== Estado simulado ===================== */
const now = Date.now();
const state = {
  bays: {
    A1: { tipo: 'Reservable', tarifa: 30, car: null, signal: true, lastSeen: now, dist: 38.6,
          reserva: { nombre: 'Ana López', hora: slot(now + 30 * MIN), creada: now - 12 * MIN } },
    A2: { tipo: 'Estándar', tarifa: 20, car: { since: now - 72 * MIN }, signal: true, lastSeen: now, dist: 4.1, reserva: null },
    A3: { tipo: 'Estándar', tarifa: 20, car: null, signal: true, lastSeen: now, dist: 39.2, reserva: null },
    A4: { tipo: 'Estándar', tarifa: 20, car: { since: now - 28 * MIN }, signal: true, lastSeen: now, dist: 3.8, reserva: null },
  },
  cartel: { down: true },
  gates: {
    entrada: { nombre: 'Pluma de entrada', corto: 'Entrada', up: false, changed: now - 3 * MIN, by: 'Operador' },
    salida:  { nombre: 'Pluma de salida',  corto: 'Salida',  up: false, changed: now - 9 * MIN, by: 'Operador' },
  },
  lights: {
    izq: { nombre: 'Faro izquierdo', corto: 'Izquierdo', mode: 'auto' },
    der: { nombre: 'Faro derecho',   corto: 'Derecho',   mode: 'auto' },
  },
  ambient: 82,
  sim: { deviceDown: false, apiDown: false },
  lastUpdate: now,
  pending: {},   // clave → { phase, target, label }
  failed: {},    // clave → { msg, spec }
  flash: {},     // clave → hora de confirmación
  selected: null,
  confirmCancel: false,
};

/* ===================== Utilidades ===================== */
// Declaraciones de función (no const) para poder usarlas al armar el estado inicial, que va arriba.
function $(s, el = document) { return el.querySelector(s); }
function hhmm(t) { return new Date(t).toLocaleTimeString('es-MX', { hour: '2-digit', minute: '2-digit', hour12: false }); }
function money(n) { return n.toLocaleString('es-MX', { style: 'currency', currency: 'MXN' }); }
function slot(t) { const d = new Date(t); d.setMinutes(Math.ceil(d.getMinutes() / 15) * 15, 0, 0); return hhmm(d); }
function dur(ms) {
  const m = Math.max(0, Math.floor(ms / MIN));
  if (m < 1) return 'menos de 1 min';
  const h = Math.floor(m / 60);
  const nb = ' '; // espacio que no se parte: "12 min" nunca queda en dos líneas
  return h ? `${h}${nb}h ${m % 60}${nb}min` : `${m}${nb}min`;
}
function ago(ms) {
  const s = Math.max(0, Math.round(ms / 1000));
  if (s > 3 * 365 * 86400) return 'nunca';   // sin ninguna lectura
  return s < 60 ? `hace ${s} s` : s < 3600 ? `hace ${Math.floor(s / 60)} min`
    : s < 86400 ? `hace ${Math.floor(s / 3600)} h` : `hace ${Math.floor(s / 86400)} días`;
}
const esc = s => String(s).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
const announce = msg => { const a = $('#announcer'); a.textContent = ''; setTimeout(() => (a.textContent = msg), 50); };
const reduceMotion = matchMedia('(prefers-reduced-motion: reduce)').matches;

function bayState(id) {
  const b = state.bays[id];
  if (!b.signal) return 'nosignal';
  if (b.car) return 'ocupado';
  if (b.reserva) return 'reservado';
  return 'libre';
}
const STATE_LABEL = { libre: 'Libre', ocupado: 'Ocupado', reservado: 'Reservado', nosignal: 'Sin señal' };
function bayStatusText(id) {
  const b = state.bays[id], st = bayState(id);
  if (st === 'ocupado') return dur(Date.now() - b.car.since);
  if (st === 'reservado') return `Reservado · ${b.reserva.hora}`;
  return STATE_LABEL[st];
}
// En automático: con datos reales manda state.faroAuto (la misma regla del NodeMCU); en la simulación, la luz ambiente
const lightOn = l => l.mode === 'on' || (l.mode === 'auto' && (state.faroAuto ?? state.ambient < UMBRAL_LUZ));
const MODE_LABEL = { auto: 'Automático', on: 'Encendido', off: 'Apagado' };
const ICON_CHEV = '<svg class="chev" width="16" height="16" viewBox="0 0 16 16" aria-hidden="true"><path d="M6 4l4 4-4 4" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"/></svg>';
// Íconos de 8 px para las filas de plumas: barra acostada = abajo, barra parada = arriba.
const ICON_GATE_DOWN = '<svg class="glyph" width="8" height="8" viewBox="0 0 8 8" aria-hidden="true"><rect y="3" width="8" height="2" rx="1" fill="#EAB308"/></svg>';
const ICON_GATE_UP = '<svg class="glyph" width="8" height="8" viewBox="0 0 8 8" aria-hidden="true"><rect x="3" width="2" height="8" rx="1" fill="#EAB308"/></svg>';
const ICON_BACK ='<svg width="16" height="16" viewBox="0 0 16 16" aria-hidden="true"><path d="M10 4L6 8l4 4" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"/></svg>';

/* ===================== Página: piezas comunes =====================
   Cada propuesta de diseño trae su propio HTML y CSS. Si no trae el contenido del mapa,
   el popover de simulación o el anunciador, se arman aquí con los mismos ids.
   Una propuesta puede definir window.DESIGN = { summary(), onRender(esTick) } antes de cargar este archivo. */
const DESIGN = window.DESIGN || {};

if (!document.querySelector('#map #bays')) {
  document.querySelector('#map').innerHTML = `
    <defs>
      <pattern id="hatch-res" width="12" height="12" patternUnits="userSpaceOnUse" patternTransform="rotate(45)">
        <rect class="pat-res-bg" width="12" height="12" fill="rgba(245,158,11,0.04)"/>
        <rect class="pat-res" width="3" height="12" fill="rgba(245,158,11,0.16)"/>
      </pattern>
      <pattern id="hatch-ns" width="12" height="12" patternUnits="userSpaceOnUse" patternTransform="rotate(45)">
        <rect class="pat-ns" width="2" height="12" fill="rgba(156,163,175,0.14)"/>
      </pattern>
      <pattern id="boom" width="16" height="16" patternUnits="userSpaceOnUse" patternTransform="rotate(45)">
        <rect class="pat-boom-a" width="16" height="16" fill="#EAB308"/>
        <rect class="pat-boom-b" width="6" height="16" fill="#1C2026"/>
      </pattern>
      <clipPath id="board-clip"><rect x="22" y="20" width="723" height="702"/></clipPath>
    </defs>
    <g aria-hidden="true">
      <rect class="board" x="22" y="20" width="723" height="702" rx="4"/>
      <rect class="wall" x="22" y="20" width="723" height="20"/>
      <rect class="wall" x="22" y="20" width="20" height="455"/>
      <rect class="wall" x="725" y="20" width="20" height="455"/>
      <line class="separator" x1="208" y1="40" x2="208" y2="262"/>
      <line class="separator" x1="384" y1="40" x2="384" y2="262"/>
      <line class="separator" x1="560" y1="40" x2="560" y2="262"/>
      <path class="paint" d="M165 508 V584 M151 570 L165 585 L179 570"/>
      <path class="paint" d="M606 584 V508 M592 522 L606 507 L620 522"/>
      <text class="paint-text" x="165" y="702">SALIDA</text>
      <text class="paint-text" x="606" y="702">ENTRADA</text>
      <rect class="caseta" x="305" y="425" width="162" height="297" rx="4"/>
      <text class="caseta-text" x="386" y="578">Caseta</text>
    </g>
    <g class="bomba" id="bomba" aria-hidden="true">
      <rect class="bomba-box" x="305" y="337" width="162" height="76" rx="4"/>
      <circle class="bomba-housing" cx="343" cy="375" r="22"/>
      <g class="bomba-fan">
        ${[0, 120, 240].map(a => `<path transform="rotate(${a} 343 375)" d="M343 375 C336 367 337 358 343 356 C349 358 350 367 343 375 Z"/>`).join('')}
        <circle cx="343" cy="375" r="3.5"/>
      </g>
      <text class="bomba-text" x="377" y="370">Bomba</text>
      <text class="bomba-sub" x="377" y="391">Apagada</text>
    </g>
    <g id="lights"></g>
    <g id="bays"></g>
    <g class="interactive gate" id="gate-salida" data-select="gate:salida" role="button" tabindex="0">
      <g class="arm-rot">
        <rect class="hit" x="128" y="425" width="180" height="44"/>
        <rect class="ring" x="130" y="431" width="176" height="32" rx="12"/>
        <rect class="arm" x="140" y="441" width="156" height="12" rx="6" fill="url(#boom)"/>
      </g>
      <rect class="device" x="288" y="439" width="16" height="16" rx="3"/>
    </g>
    <g class="interactive gate" id="gate-entrada" data-select="gate:entrada" role="button" tabindex="0">
      <g class="arm-rot">
        <rect class="hit" x="464" y="610" width="180" height="44"/>
        <rect class="ring" x="466" y="616" width="176" height="32" rx="12"/>
        <rect class="arm" x="476" y="626" width="156" height="12" rx="6" fill="url(#boom)"/>
      </g>
      <rect class="device" x="468" y="624" width="16" height="16" rx="3"/>
    </g>`;
}

if (!document.querySelector('#sim')) {
  document.body.insertAdjacentHTML('beforeend', `
    <div id="sim" popover>
      <h2>Simulación</h2>
      <p class="help">Solo existe en el prototipo. En el dashboard real estos cambios vienen de la maqueta.</p>
      <fieldset><legend>Autos en los cajones</legend><div class="grid2">
        ${['A1', 'A2', 'A3', 'A4'].map(id => `<label class="check"><input type="checkbox" data-sim="car" value="${id}">Auto en ${id}</label>`).join('')}
      </div></fieldset>
      <fieldset><legend>Ambiente</legend>
        <label class="check"><input type="checkbox" data-sim="night">Es de noche</label></fieldset>
      <fieldset><legend>Fallas</legend>
        <label class="check"><input type="checkbox" data-sim="nosignal">Sensor de A3 sin señal</label>
        <label class="check"><input type="checkbox" data-sim="deviceDown">La maqueta no responde a las acciones</label>
        <label class="check"><input type="checkbox" data-sim="apiDown">Servidor sin conexión</label></fieldset>
      <div class="foot"><button class="btn" popovertarget="sim" popovertargetaction="hide">Listo</button></div>
    </div>`);
}
if (!document.querySelector('#announcer')) {
  document.body.insertAdjacentHTML('beforeend', '<div class="sr-only" aria-live="polite" id="announcer"></div>');
}

/* ===================== Construcción del mapa ===================== */
const CAR = `
  <rect class="car-body" width="80" height="128" rx="18"/>
  <path class="car-glass" d="M12 36 Q40 26 68 36 L64 58 Q40 52 16 58 Z"/>
  <path class="car-glass" d="M15 100 Q40 96 65 100 L67 113 Q40 119 13 113 Z"/>`;
const CARTEL = `
  <rect class="device" x="50" y="183" width="28" height="56" rx="4"/>
  <g class="cartel-arm">
    <rect x="64" y="245" width="100" height="14" rx="3"/>
    <text x="114" y="255.5">RESERVADO</text>
  </g>
  <circle cx="64" cy="252" r="4" fill="var(--map-device-edge)"/>`;

$('#bays').innerHTML = BAYS.map(b => `
  <g class="interactive bay" id="bay-${b.id}" data-select="bay:${b.id}" role="button" tabindex="0">
    <circle class="led" cx="${b.cx}" cy="30" r="6"/>
    <rect class="bay-fill" x="${b.x0}" y="40" width="${b.x1 - b.x0}" height="222"/>
    <rect class="bay-pad" x="${b.x0 + 8}" y="48" width="${b.x1 - b.x0 - 16}" height="208" rx="16"/>
    <circle class="sensor" cx="${b.cx}" cy="72" r="10"/>
    <circle class="sensor" cx="${b.cx}" cy="123" r="10"/>
    <g transform="translate(${b.lx - 40} 52)"><g class="car-anim">${DESIGN.car || CAR}</g></g>
    <text class="bay-id" x="${b.lx}" y="206">${b.id}</text>
    <text class="bay-status" x="${b.lx}" y="238"></text>
    ${b.id === 'A1' ? CARTEL : ''}
    <rect class="ring" x="${b.x0 + 4}" y="44" width="${b.x1 - b.x0 - 8}" height="214" rx="6"/>
  </g>`).join('');

const hex = (cx, cy, r) => [0, 60, 120, 180, 240, 300]
  .map(a => `${(cx + r * Math.cos(a * Math.PI / 180)).toFixed(1)},${(cy + r * Math.sin(a * Math.PI / 180)).toFixed(1)}`).join(' ');
$('#lights').innerHTML = LIGHTS.map(l => `
  <g class="interactive light" id="light-${l.id}" data-select="light:${l.id}" role="button" tabindex="0">
    <circle class="halo" cx="${l.cx}" cy="${l.cy}" r="130" fill="url(#halo-grad)" clip-path="url(#board-clip)"/>
    <rect class="hit" x="${l.cx - 42}" y="${l.cy - 42}" width="84" height="84"/>
    <rect class="ring" x="${l.cx - 44}" y="${l.cy - 44}" width="88" height="88" rx="14"/>
    <polygon class="hex" points="${hex(l.cx, l.cy, 34)}"/>
    <circle class="lens" cx="${l.cx}" cy="${l.cy}" r="9"/>
    <text class="light-tag" x="${l.cx}" y="${l.cy + 66}">Manual</text>
  </g>`).join('');

/* ===================== Render del mapa ===================== */
const BOMBA_SIN_SENAL_MS = 2 * 60 * 1000;
function renderMap() {
  const sel = state.selected;
  for (const b of BAYS) {
    const g = $(`#bay-${b.id}`), st = bayState(b.id);
    g.dataset.state = st;
    g.classList.toggle('is-selected', sel === `bay:${b.id}`);
    // En A1 el rayado (y el cartel, si está abajo) ya dicen "reservado": el texto solo da la hora,
    // y así no choca con la caja del cartel.
    $('.bay-status', g).textContent = st === 'reservado' && b.id === 'A1'
      ? `Llega ${state.bays.A1.reserva.hora}` : bayStatusText(b.id);
    let label = `Cajón ${b.id}, ${STATE_LABEL[st].toLowerCase()}`;
    if (st === 'ocupado') label += `, ${bayStatusText(b.id)}`;
    if (st === 'reservado') label += ` a las ${state.bays[b.id].reserva.hora}`;
    g.setAttribute('aria-label', label);
  }
  const a1 = $('#bay-A1');
  a1.classList.toggle('cartel-down', state.cartel.down);
  a1.classList.toggle('cartel-pending', !!state.pending.cartel);
  a1.classList.toggle('is-pending', !!state.pending.cartel);
  a1.classList.toggle('is-failed', !!state.failed.cartel);

  for (const [id, gt] of Object.entries(state.gates)) {
    const el = $(`#gate-${id}`), key = `gate:${id}`;
    el.classList.toggle('is-up', gt.up);
    el.classList.toggle('is-pending', !!state.pending[key]);
    el.classList.toggle('is-failed', !!state.failed[key]);
    el.classList.toggle('is-selected', sel === key);
    el.setAttribute('aria-label', `${gt.nombre}, ${gt.up ? 'arriba' : 'abajo'}`);
  }
  for (const [id, l] of Object.entries(state.lights)) {
    const el = $(`#light-${id}`), key = el.dataset.select;   // si los faros están conectados juntos, comparten la misma clave
    el.classList.toggle('is-on', lightOn(l));
    el.classList.toggle('is-manual', l.mode !== 'auto');
    el.classList.toggle('is-pending', !!state.pending[key]);
    el.classList.toggle('is-failed', !!state.failed[key]);
    el.classList.toggle('is-selected', sel === key);
    el.setAttribute('aria-label', `${l.nombre}, ${lightOn(l) ? 'encendido' : 'apagado'}, modo ${MODE_LABEL[l.mode].toLowerCase()}`);
  }
  // Bomba de agua de la caseta: en la base es el Ventilador (state.vent). Su NodeMCU manda la temperatura
  // al menos cada 30 s; si la última tiene más de 2 min (o nunca llegó), ya no sabemos cómo está.
  const bombaSinSenal = !!state.real && (!state.tempFecha || Date.now() - state.tempFecha > BOMBA_SIN_SENAL_MS);
  $('#bomba').classList.toggle('is-nosignal', bombaSinSenal);
  $('#bomba').classList.toggle('is-on', !bombaSinSenal && !!state.vent);
  $('.bomba-sub').textContent = bombaSinSenal ? 'Sin señal'
    : state.vent ? `Calor · ${state.temp != null ? Math.round(state.temp) + ' °C' : 'encendida'}` : 'Apagada';
  $('#map').classList.toggle('is-stale', state.sim.apiDown);
}

function renderTop() {
  const off = state.sim.apiDown;
  $('#live')?.classList.toggle('is-off', off);
  const txt = $('#live-text'), agoEl = $('#live-ago');
  if (txt) txt.textContent = off ? 'Sin conexión' : 'En vivo';
  if (agoEl) agoEl.textContent = `· ${off ? 'último dato' : 'actualizado'} ${ago(Date.now() - state.lastUpdate)}`;
  $('#banner')?.classList.toggle('is-visible', off);
}

/* ===================== Panel ===================== */
function pendingStatus(key) {
  const p = state.pending[key];
  if (!p) return '';
  return `<p class="status"><span class="spin" aria-hidden="true"></span>${p.phase === 'sending' ? 'Enviando…' : 'Esperando a la maqueta…'}</p>`;
}
function failedAlert(key) {
  const f = state.failed[key];
  if (!f) return '';
  return `<div class="alert" role="alert"><p><strong>La maqueta no respondió</strong>${esc(f.msg)}</p>
    <div><button class="btn btn-sm" data-action="retry" data-key="${key}">Reintentar</button></div></div>`;
}
function flashStatus(key) {
  const t = state.flash[key];
  return t ? `<p class="status ok">Confirmado por la maqueta · ${hhmm(t)}</p>` : '';
}
const offNote = key => state.sim.apiDown ? '<p class="note">Sin conexión con el servidor: las acciones están desactivadas.</p>'
  : !state.real ? ''
  : key?.startsWith('gate:') ? '<p class="note">La pluma sube, espera 5 s y baja sola.</p>' : '';
// Con datos reales se controlan las plumas y los faros (tabla Comando) y el cartel (tabla Reservacion).
// Las plumas bajan solas: mientras están arriba no hay nada que pedir.
const blocked = key => state.sim.apiDown || !!state.pending[key]
  || (!!state.real && !!state.gates[key.split(':')[1]]?.up);

function panelSummary() {
  const ocupados = BAYS.filter(b => bayState(b.id) === 'ocupado').length;
  const bayRows = BAYS.map(b => {
    const st = bayState(b.id);
    const val = st === 'ocupado' ? `<span data-since="${state.bays[b.id].car.since}"></span>` : esc(bayStatusText(b.id));
    return `<li><button class="row" data-select="bay:${b.id}">
      <span class="dot s-${st}" aria-hidden="true"></span><span class="row-name">${b.id}</span>
      <span class="row-val">${val}</span>${ICON_CHEV}</button></li>`;
  }).join('');
  const gateRows = Object.entries(state.gates).map(([id, g]) => {
    const key = `gate:${id}`;
    const val = state.pending[key] ? '<span class="spin" aria-hidden="true"></span>Enviando'
      : state.failed[key] ? 'Sin respuesta' : (g.up ? 'Arriba' : 'Abajo');
    return `<li><button class="row" data-select="${key}">${g.up ? ICON_GATE_UP : ICON_GATE_DOWN}<span class="row-name">${g.corto}</span>
      <span class="row-val${state.failed[key] ? ' is-failed' : ''}">${val}</span>${ICON_CHEV}</button></li>`;
  }).join('');
  const lightRows = Object.entries(state.lights).map(([id, l]) => {
    const key = `light:${id}`;
    const val = state.pending[key] ? '<span class="spin" aria-hidden="true"></span>Enviando'
      : state.failed[key] ? 'Sin respuesta'
      : `${lightOn(l) ? 'Encendido' : 'Apagado'}${l.mode === 'auto' ? '' : ' · Manual'}`;
    return `<li><button class="row" data-select="${key}"><span class="dot ${lightOn(l) ? 'is-light-on' : 'is-light-off'}" aria-hidden="true"></span><span class="row-name">${l.corto}</span>
      <span class="row-val${state.failed[key] ? ' is-failed' : ''}">${val}</span>${ICON_CHEV}</button></li>`;
  }).join('');
  return `
    <h2 class="h-title">Resumen</h2>
    <p class="kpi"><strong>${ocupados}</strong>de 4 cajones ocupados</p>
    <h3 class="sec">Cajones</h3><ul class="rows">${bayRows}</ul>
    <h3 class="sec">Plumas</h3><ul class="rows">${gateRows}</ul>
    <h3 class="sec">Faros</h3><ul class="rows">${lightRows}</ul>
    <p class="help" style="margin-top:8px">Luz ambiente ${state.ambient}&nbsp;% · ${state.ambient < UMBRAL_LUZ ? 'noche' : 'día'}</p>`;
}

function panelBay(id) {
  const b = state.bays[id], st = bayState(id);
  const props = [];
  if (st === 'ocupado') {
    props.push(['Llegó', hhmm(b.car.since)],
      ['Tiempo', `<span data-since="${b.car.since}"></span>`],
      ['Tarifa', `${money(b.tarifa)} / h`],
      ['Cobro hasta ahora', `<span data-cost="${b.car.since}" data-rate="${b.tarifa}"></span>`]);
  }
  if (st === 'reservado') {
    props.push(['Para', esc(b.reserva.nombre)], ['Llega a las', b.reserva.hora]);
    if (b.reserva.creada) props.push(['Hecha a las', hhmm(b.reserva.creada)]);
  }
  if (st === 'nosignal') props.push(['Última lectura', `<span data-ago="${b.lastSeen}"></span>`]);
  if (st !== 'ocupado') props.push(['Tarifa', `${money(b.tarifa)} / h`]);
  props.push(['Tipo', b.tipo]);
  if (id === 'A1') props.push(['Cartel', state.cartel.down ? 'Abajo · dice “Reservado”' : 'Arriba']);
  if (b.signal) props.push(['Sensor', `<span data-dist="${id}"></span>`]);

  let actions = '';
  if (st === 'nosignal') {
    actions = `<p class="note">El sensor de este cajón dejó de enviar datos. Revisa la conexión de su NodeMCU. Mientras tanto no se sabe si hay un auto.</p>`;
  } else if (id !== 'A1' && st === 'libre') {
    actions = `<p class="note">Solo A1 se puede reservar: es el único cajón con cartel “Reservado” en la maqueta.</p>`;
  } else if (id === 'A1' && st === 'libre') {
    const lock = blocked('cartel');
    actions = `
      <form class="actions" data-form="reserve" style="margin-top:0;padding-top:0;border:0">
        <h3 class="sec">Reservar A1</h3>
        <label class="field"><span>Nombre</span>${state.usuarios
          ? `<select name="nombre" required><option value="">${state.usuarios.length ? 'Elige un usuario' : 'No hay usuarios en la base'}</option>${state.usuarios.map(u => `<option value="${u.id}">${esc(u.nombre)}</option>`).join('')}</select>`
          : '<input name="nombre" required autocomplete="off" placeholder="Ej. Ana López">'}</label>
        <label class="field"><span>Hora de llegada</span><input name="hora" type="time" required value="${slot(Date.now() + 15 * MIN)}"></label>
        <button class="btn btn-primary btn-block" type="submit" aria-disabled="${lock}">Reservar</button>
        <p class="help">El cartel “Reservado” de la maqueta bajará al confirmar.</p>
        ${pendingStatus('cartel')}${failedAlert('cartel')}${flashStatus('cartel')}${offNote()}
      </form>`;
  } else if (id === 'A1' && st === 'reservado') {
    const lock = blocked('cartel');
    actions = state.confirmCancel
      ? `<div class="confirm" role="group" aria-label="Confirmar cancelación">
           <p>¿Cancelar la reservación de ${esc(b.reserva.nombre)}? El cartel de la maqueta subirá.</p>
           <div class="btns">
             <button class="btn btn-danger" data-action="cancel-yes">Sí, cancelar</button>
             <button class="btn" data-action="cancel-no">No</button>
           </div>
         </div>`
      : `<button class="btn btn-danger btn-block" data-action="cancel-ask" aria-disabled="${lock}">Cancelar reservación</button>`;
    actions += pendingStatus('cartel') + failedAlert('cartel') + flashStatus('cartel') + offNote();
  } else if (id === 'A1') {
    actions = pendingStatus('cartel') + failedAlert('cartel') + flashStatus('cartel');
  }

  return `
    <button class="back" data-action="back">${ICON_BACK}Resumen</button>
    <p class="eyebrow">Cajón</p>
    <div class="title-row"><h2 class="h-title lg">${id}</h2>
      <span class="pill s-${st}"><span class="dot" aria-hidden="true"></span>${STATE_LABEL[st]}</span></div>
    <dl class="props">${props.map(([k, v]) => `<dt>${k}</dt><dd>${v}</dd>`).join('')}</dl>
    ${actions ? `<div class="actions">${actions}</div>` : ''}`;
}

function panelGate(id) {
  const g = state.gates[id], key = `gate:${id}`, p = state.pending[key];
  // El botón mismo cuenta el progreso; no hace falta otra línea de estado debajo.
  const label = p ? (p.phase === 'sending' ? 'Enviando…' : 'Esperando a la maqueta…') : (!g.up ? 'Levantar pluma' : state.real ? 'Baja sola…' : 'Bajar pluma');
  return `
    <button class="back" data-action="back">${ICON_BACK}Resumen</button>
    <p class="eyebrow">Pluma</p>
    <div class="title-row"><h2 class="h-title lg">${g.corto}</h2>
      <span class="pill">${g.up ? ICON_GATE_UP : ICON_GATE_DOWN}${g.up ? 'Arriba' : 'Abajo'}</span></div>
    <dl class="props">
      <dt>Último cambio</dt><dd>${g.changed ? hhmm(g.changed) : '—'}</dd>
      <dt>Hecho por</dt><dd>${g.by}</dd>
    </dl>
    <div class="actions">
      <button class="btn btn-primary btn-block" data-action="gate" data-id="${id}" aria-disabled="${blocked(key)}">
        ${p ? '<span class="spin" aria-hidden="true"></span>' : ''}${label}</button>
      ${failedAlert(key)}${flashStatus(key)}${offNote(key)}
    </div>`;
}

function panelLight(id) {
  const l = state.lights[id], key = `light:${id}`, p = state.pending[key], lock = blocked(key);
  const opts = ['auto', 'on', 'off'].map(m => `
    <label><input type="radio" name="mode" value="${m}" ${l.mode === m ? 'checked' : ''}>
      <span>${p && p.target === m ? '<span class="spin" aria-hidden="true"></span>' : ''}${MODE_LABEL[m]}</span></label>`).join('');
  // Con datos reales, la propuesta pone state.luzRegla / state.luzDetalle (lectura del sensor, sin porcentaje)
  const help = l.mode === 'auto'
    ? (state.luzRegla || `Se enciende solo cuando la luz ambiente baja de ${UMBRAL_LUZ}&nbsp;%.`)
    : 'Modo manual: no responde a la fotorresistencia hasta que vuelvas a Automático.';
  return `
    <button class="back" data-action="back">${ICON_BACK}Resumen</button>
    <p class="eyebrow">Faro</p>
    <div class="title-row"><h2 class="h-title lg">${l.corto}</h2>
      <span class="pill"><span class="dot ${lightOn(l) ? 'is-light-on' : 'is-light-off'}" aria-hidden="true"></span>${lightOn(l) ? 'Encendido' : 'Apagado'}</span></div>
    <dl class="props">
      ${state.luzDetalle != null
        ? `<dt>Sensor de luz</dt><dd>${state.luzDetalle}</dd>`
        : `<dt>Luz ambiente</dt><dd>${state.ambient}&nbsp;% · ${state.ambient < UMBRAL_LUZ ? 'noche' : 'día'}</dd>`}
    </dl>
    <div class="actions">
      <h3 class="sec">Modo</h3>
      <div class="seg" role="radiogroup" aria-label="Modo del faro" aria-disabled="${lock}">${opts}</div>
      <p class="help">${help}</p>
      ${pendingStatus(key)}${failedAlert(key)}${flashStatus(key)}${offNote(key)}
    </div>`;
}

let lastPanelSig = '';
function renderPanel() {
  const sel = state.selected;
  const sig = JSON.stringify([sel, state.confirmCancel, state.bays, state.cartel, state.gates, state.lights,
    state.ambient, state.sim, state.usuarios, state.pending, state.failed, state.flash,
    BAYS.map(b => bayState(b.id))], (k, v) => (k === 'dist' || k === 'lastSeen' ? undefined : v));
  if (sig === lastPanelSig) return;
  lastPanelSig = sig;

  const panel = $('#panel');
  const focusKey = focusSelector(document.activeElement, panel);
  const [type, id] = sel ? sel.split(':') : [];
  panel.innerHTML = !sel ? (DESIGN.summary || panelSummary)() : type === 'bay' ? panelBay(id) : type === 'gate' ? panelGate(id) : panelLight(id);
  if (focusKey) { const el = $(focusKey, panel); if (el) el.focus(); }
  updateTicks();
}
function focusSelector(el, panel) {
  if (!el || !panel.contains(el) || el === panel) return null;
  if (el.dataset.action) return `[data-action="${el.dataset.action}"]${el.dataset.id ? `[data-id="${el.dataset.id}"]` : ''}`;
  if (el.dataset.select) return `[data-select="${el.dataset.select}"]`;
  if (el.name === 'mode') return `input[name="mode"][value="${el.value}"]`;
  if (el.name) return `[name="${el.name}"]`;
  return null;
}

function updateTicks() {
  const t = Date.now();
  document.querySelectorAll('[data-since]').forEach(e => (e.textContent = dur(t - +e.dataset.since)));
  document.querySelectorAll('[data-cost]').forEach(e => {
    e.textContent = money(Math.round((t - +e.dataset.cost) / 3600000 * +e.dataset.rate * 100) / 100);
  });
  document.querySelectorAll('[data-ago]').forEach(e => (e.textContent = ago(t - +e.dataset.ago)));
  document.querySelectorAll('[data-dist]').forEach(e => {
    const b = state.bays[e.dataset.dist];
    e.textContent = `${b.dist.toFixed(1)} cm · ${ago(t - b.lastSeen)}`;
  });
}

function render() { renderMap(); renderTop(); renderPanel(); DESIGN.onRender?.(false); }

/* ===================== Acciones =====================
   Con spec.enviar, la orden va a la maqueta de verdad; sin él, se simula la tabla Comando. */
function command(key, spec) {
  if (state.sim.apiDown || state.pending[key]) return;
  delete state.failed[key];
  delete state.flash[key];
  state.pending[key] = { phase: 'sending', target: spec.target };
  render();
  const esperando = () => {
    if (!state.pending[key]) return;
    state.pending[key].phase = 'waiting';
    render();
  };
  const terminar = error => {
    delete state.pending[key];
    if (error) {
      state.failed[key] = { msg: error, spec };
      announce(`La maqueta no respondió. ${error}`);
    } else {
      spec.run();
      state.flash[key] = Date.now();
      setTimeout(() => { delete state.flash[key]; render(); }, 4000);
      announce(spec.ok);
    }
    render();
  };
  if (spec.enviar) { spec.enviar(esperando).then(() => terminar(null), e => terminar(e.message)); return; }
  setTimeout(esperando, 500);
  const fails = state.sim.deviceDown;
  setTimeout(() => terminar(fails ? spec.fail() : null), fails ? TIMEOUT_MAQUETA : 1200 + Math.random() * 800);
}

function toggleGate(id) {
  const g = state.gates[id], target = !g.up;
  command(`gate:${id}`, {
    target,
    enviar: state.real ? esperando => state.mandar(`gate:${id}`, 'levantar', esperando) : null,
    run: () => { g.up = target; g.changed = Date.now(); g.by = 'Operador'; g.operador = Date.now(); },
    ok: `${g.nombre} ${target ? 'arriba' : 'abajo'}`,
    fail: () => `La pluma sigue ${g.up ? 'arriba' : 'abajo'}.`,
  });
}
function setLightMode(id, mode) {
  const l = state.lights[id];
  if (mode === l.mode) return;
  command(`light:${id}`, {
    target: mode,
    enviar: state.real ? esperando => state.mandar(`light:${id}`, { auto: 'automatico', on: 'encender', off: 'apagar' }[mode], esperando) : null,
    run: () => { l.mode = mode; l.operador = Date.now(); },
    ok: `${l.nombre} en modo ${MODE_LABEL[mode].toLowerCase()}`,
    fail: () => `El faro sigue en ${MODE_LABEL[l.mode].toLowerCase()}.`,
  });
}
function cartelCommand(down, enviar) {
  command('cartel', {
    target: down,
    enviar,
    run: () => { state.cartel.down = down; state.cartel.operador = Date.now(); },
    ok: down ? 'Cartel de A1 abajo' : 'Cartel de A1 arriba',
    fail: () => down ? 'La reservación se guardó, pero el cartel sigue arriba.' : 'La reservación se canceló, pero el cartel sigue abajo.',
  });
}
function reserve(nombre, hora) {
  if (blocked('cartel') || !nombre) return;
  if (state.real) { cartelCommand(true, state.reservar(nombre, hora)); return; }
  state.bays.A1.reserva = { nombre, hora, creada: Date.now() };
  announce(`A1 reservado para ${nombre} a las ${hora}`);
  cartelCommand(true);
}
function cancelReservation() {
  state.confirmCancel = false;
  if (state.real) { cartelCommand(false, state.cancelarReserva(state.bays.A1.reserva.id)); return; }
  state.bays.A1.reserva = null;
  announce('Reservación de A1 cancelada');
  cartelCommand(false);
}

/* ===================== Selección ===================== */
let lastTrigger = null;
function select(key, opts = {}) {
  state.selected = key;
  state.confirmCancel = false;
  render();
  if (key && opts.fromMap && matchMedia('(max-width: 960px)').matches) {
    $('#panel').scrollIntoView({ behavior: reduceMotion ? 'auto' : 'smooth', block: 'start' });
  }
  if (!key && opts.restoreFocus && lastTrigger) lastTrigger.focus();
}

const map = $('#map');
map.addEventListener('click', e => {
  const t = e.target.closest('[data-select]');
  if (t) { lastTrigger = t; select(t.dataset.select, { fromMap: true }); }
  else select(null);
});
map.addEventListener('keydown', e => {
  const t = e.target.closest('[data-select]');
  if (t && (e.key === 'Enter' || e.key === ' ')) {
    e.preventDefault();
    lastTrigger = t;
    select(t.dataset.select, { fromMap: true });
  }
});
document.addEventListener('keydown', e => {
  if (e.key === 'Escape' && state.selected && !$('#sim').matches(':popover-open')) select(null, { restoreFocus: true });
});

const panel = $('#panel');
panel.addEventListener('click', e => {
  const s = e.target.closest('[data-select]');
  if (s) { lastTrigger = $(`#map [data-select="${s.dataset.select}"]`); select(s.dataset.select); panel.focus(); return; }
  const a = e.target.closest('[data-action]');
  if (!a || a.getAttribute('aria-disabled') === 'true') return;
  const act = a.dataset.action;
  if (act === 'back') select(null, { restoreFocus: true });
  if (act === 'gate') toggleGate(a.dataset.id);
  if (act === 'cancel-ask') { state.confirmCancel = true; render(); $('[data-action="cancel-no"]', panel)?.focus(); }
  if (act === 'cancel-no') { state.confirmCancel = false; render(); $('[data-action="cancel-ask"]', panel)?.focus(); }
  if (act === 'cancel-yes') cancelReservation();
  if (act === 'retry') { const f = state.failed[a.dataset.key]; if (f && !blocked(a.dataset.key)) command(a.dataset.key, f.spec); }
});
panel.addEventListener('change', e => {
  if (e.target.name !== 'mode') return;
  const id = state.selected.split(':')[1];
  const key = `light:${id}`;
  if (blocked(key)) { lastPanelSig = ''; renderPanel(); return; }
  setLightMode(id, e.target.value);
});
panel.addEventListener('submit', e => {
  e.preventDefault();
  const f = new FormData(e.target);
  reserve(String(f.get('nombre')).trim(), String(f.get('hora')));
});

/* ===================== Simulación ===================== */
const sim = $('#sim');
sim.addEventListener('toggle', e => {
  if (e.newState !== 'open') return;
  sim.querySelectorAll('[data-sim="car"]').forEach(c => (c.checked = !!state.bays[c.value].car));
  $('[data-sim="night"]', sim).checked = state.ambient < UMBRAL_LUZ;
  $('[data-sim="nosignal"]', sim).checked = !state.bays.A3.signal;
  $('[data-sim="deviceDown"]', sim).checked = state.sim.deviceDown;
  $('[data-sim="apiDown"]', sim).checked = state.sim.apiDown;
});
sim.addEventListener('change', e => {
  const c = e.target, kind = c.dataset.sim;
  if (kind === 'car') {
    const b = state.bays[c.value];
    b.car = c.checked ? { since: Date.now() } : null;
    b.dist = c.checked ? 4 : 39;
    b.lastSeen = Date.now();
    if (c.checked && c.value === 'A1' && b.reserva) {
      // Automático (sin comando): llegó el auto reservado, el NodeMCU sube el cartel solo.
      b.reserva = null;
      state.cartel.down = false;
      announce('Llegó el auto reservado a A1. El cartel subió.');
    } else {
      announce(c.checked ? `Auto entró a ${c.value}` : `Auto salió de ${c.value}`);
    }
  }
  if (kind === 'night') state.ambient = c.checked ? 12 : 82;
  if (kind === 'nosignal') { state.bays.A3.signal = !c.checked; state.bays.A3.lastSeen = Date.now(); }
  if (kind === 'deviceDown') state.sim.deviceDown = c.checked;
  if (kind === 'apiDown') { state.sim.apiDown = c.checked; if (!c.checked) state.lastUpdate = Date.now(); }
  render();
});

/* ===================== Reloj y "consulta" periódica ===================== */
setInterval(() => {
  if (!state.sim.apiDown && !state.real) {   // con datos reales, los valores los pone quien consulta la API
    state.lastUpdate = Date.now();
    for (const b of Object.values(state.bays)) {
      if (!b.signal) continue;
      b.lastSeen = Date.now();
      b.dist = Math.max(2, b.dist + (Math.random() - 0.5) * 0.4);
    }
  }
}, 2000);
setInterval(() => { renderMap(); renderTop(); updateTicks(); DESIGN.onRender?.(true); }, 1000);

render();
