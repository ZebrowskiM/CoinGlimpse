// For a same-origin CoinGlimpse backend, replace this path with the analysis route.
const analysisUrl = './analysis.json';
const series = [
  { key: 'price', color: '#195c82', dash: [] },
  { key: 'sma', color: '#9b4a14', dash: [9, 4] },
  { key: 'ema', color: '#26734f', dash: [2, 4] }
];

function render(analysis) {
  const { coinId, currency, points, smaPeriod, emaPeriod } = analysis;
  const status = document.querySelector('#status');
  if (!points.length) {
    status.textContent = 'No observations available.';
    return;
  }

  const canvas = document.querySelector('canvas');
  const ctx = canvas.getContext('2d');
  const times = points.map(point => Date.parse(point.timestamp));
  const prices = points.flatMap(point => series.map(line => point[line.key])).filter(Number.isFinite);
  const low = Math.min(...prices);
  const high = Math.max(...prices);
  const left = 60, right = canvas.width - 45, top = 20, bottom = canvas.height - 35;
  const x = time => left + (right - left) * (time - times[0]) / (times.at(-1) - times[0] || 1);
  const y = value => high === low ? (top + bottom) / 2 : bottom - (bottom - top) * (value - low) / (high - low);
  const dateLabel = time => new Date(time).toISOString().slice(0, 10);
  ctx.fillStyle = '#34464b';
  ctx.font = '14px system-ui';
  ctx.fillText(String(high), 2, top);
  if (low !== high) ctx.fillText(String(low), 2, bottom);
  ctx.fillText(dateLabel(times[0]), left, bottom + 25);
  ctx.textAlign = 'right';
  ctx.fillText(dateLabel(times.at(-1)), right, bottom + 25);

  for (const { key, color, dash } of series) {
    ctx.strokeStyle = ctx.fillStyle = color;
    ctx.lineWidth = 2;
    ctx.setLineDash(dash);
    ctx.beginPath();
    let previous;
    points.forEach((point, i) => {
      const value = point[key];
      if (!Number.isFinite(value)) {
        previous = undefined;
        return;
      }
      const time = times[i];
      if (previous === undefined || time - previous > 86400000) ctx.moveTo(x(time), y(value));
      else ctx.lineTo(x(time), y(value));
      ctx.fillRect(x(time) - 2, y(value) - 2, 4, 4);
      previous = time;
    });
    ctx.stroke();
  }

  for (const [i, point] of points.entries()) {
    const row = document.querySelector('tbody').insertRow();
    for (const value of [dateLabel(times[i]), point.price, point.sma, point.ema]) {
      row.insertCell().textContent = value ?? '—';
    }
  }
  const source = analysisUrl === './analysis.json' ? 'Synthetic fixture' : 'CoinGecko aggregate';
  status.textContent = source + ' · ' + coinId + ' · ' + currency + ' · daily UTC';
  document.querySelector('#legend').textContent =
    'Solid blue: price · Dashed orange: SMA (' + smaPeriod + ') · Dotted green: EMA (' + emaPeriod + ')';
  document.querySelector('figure').hidden = false;
  document.querySelector('details').hidden = false;
}

try {
  const response = await fetch(analysisUrl);
  if (!response.ok) throw new Error('HTTP ' + response.status);
  render(await response.json());
} catch (error) {
  document.querySelector('#status').textContent = 'Could not load analysis: ' + error.message;
}
