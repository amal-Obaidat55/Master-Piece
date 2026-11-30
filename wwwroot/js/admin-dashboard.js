(() => {
  const chart = document.querySelector('[data-report-trend]');
  if (!chart) return;

  const canvas = chart.querySelector('canvas');
  const context = canvas.getContext('2d');
  if (!context) return;

  const tip = chart.querySelector('.reports-chart-tip');
  const points = Array.from(chart.querySelectorAll('[data-report-point]'), row => ({
    label: row.dataset.label,
    created: Number(row.dataset.created),
    completed: Number(row.dataset.completed)
  }));
  const maximum = Math.max(4, Math.ceil(Math.max(...points.map(point => point.created)) / 4) * 4);
  const padding = { left: 32, right: 15, top: 14, bottom: 24 };
  let active = -1;

  function draw() {
    const width = canvas.clientWidth;
    const height = canvas.clientHeight;
    if (!width || !height) return;

    const ratio = window.devicePixelRatio || 1;
    canvas.width = Math.round(width * ratio);
    canvas.height = Math.round(height * ratio);
    context.setTransform(ratio, 0, 0, ratio, 0, 0);

    const theme = getComputedStyle(chart);
    const color = name => theme.getPropertyValue(name).trim();
    const plotWidth = width - padding.left - padding.right;
    const plotHeight = height - padding.top - padding.bottom;
    const x = index => padding.left + (plotWidth * index) / (points.length - 1);
    const y = value => padding.top + plotHeight * (1 - value / maximum);

    context.font = '11px ' + color('--font-body');
    context.strokeStyle = color('--report-line');
    context.fillStyle = color('--text-2');
    context.textAlign = 'right';
    context.textBaseline = 'middle';
    for (let index = 0; index <= 4; index++) {
      const value = maximum * index / 4;
      const ruleY = y(value);
      context.beginPath();
      context.moveTo(padding.left, ruleY);
      context.lineTo(width - padding.right, ruleY);
      context.stroke();
      context.fillText(value, padding.left - 8, ruleY);
    }

    context.textBaseline = 'bottom';
    points.forEach((point, index) => {
      context.textAlign = index === 0 ? 'left' : index === points.length - 1 ? 'right' : 'center';
      context.fillText(point.label, x(index), height - 4);
    });

    function trace(key) {
      context.beginPath();
      points.forEach((point, index) => {
        if (index === 0) context.moveTo(x(index), y(point[key]));
        else context.lineTo(x(index), y(point[key]));
      });
    }

    const createdColor = color('--report-chart-one');
    const completedColor = color('--report-chart-two');
    trace('created');
    context.lineTo(x(points.length - 1), y(0));
    context.lineTo(x(0), y(0));
    context.closePath();
    context.globalAlpha = 0.085;
    context.fillStyle = createdColor;
    context.fill();
    context.globalAlpha = 1;

    trace('created');
    context.lineJoin = 'round';
    context.lineWidth = 2.8;
    context.strokeStyle = createdColor;
    context.stroke();

    trace('completed');
    context.setLineDash([5, 4]);
    context.lineWidth = 1.9;
    context.strokeStyle = completedColor;
    context.stroke();
    context.setLineDash([]);

    if (active < 0) {
      tip.hidden = true;
      return;
    }
    context.strokeStyle = color('--text-3');
    context.lineWidth = 1;
    context.beginPath();
    context.moveTo(x(active), padding.top);
    context.lineTo(x(active), y(0));
    context.stroke();
    context.fillStyle = createdColor;
    context.beginPath();
    context.arc(x(active), y(points[active].created), 4, 0, 2 * Math.PI);
    context.fill();

    const title = document.createElement('strong');
    title.textContent = points[active].label;
    const details = document.createElement('span');
    details.textContent = points[active].created + ' created · ' + points[active].completed + ' completed';
    tip.replaceChildren(title, details);
    tip.hidden = false;
    tip.style.left = Math.max(2, Math.min(width - tip.offsetWidth - 2, x(active) - tip.offsetWidth / 2)) + 'px';
    tip.style.top = '2px';
  }

  function selectPoint(event) {
    const bounds = canvas.getBoundingClientRect();
    const position = event.clientX - bounds.left - padding.left;
    const span = bounds.width - padding.left - padding.right;
    const index = Math.round(position / span * (points.length - 1));
    const next = Math.max(0, Math.min(points.length - 1, index));
    if (next === active) return;
    active = next;
    draw();
  }

  canvas.addEventListener('pointermove', selectPoint);
  canvas.addEventListener('pointerdown', selectPoint);
  canvas.addEventListener('pointerleave', () => {
    active = -1;
    draw();
  });
  new ResizeObserver(draw).observe(canvas);
  new MutationObserver(draw).observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
  draw();
})();

