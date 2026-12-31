const root = document.documentElement
const language = document.querySelector('#language')
const viewer = document.querySelector('#viewer')
const addRepo = document.querySelector('#add-repo')

// The Japanese page is usable without JavaScript. Keep its original text and links.
const translations = []
for (const [attribute, key] of [['data-en', 'textContent'], ['data-alt', 'alt'], ['data-href', 'href']]) {
  for (const element of document.querySelectorAll('[' + attribute + ']')) {
    translations.push([element, key, element[key], element.getAttribute(attribute)])
  }
}
const localizedShots = document.querySelectorAll('.shot[href*="-ja."]')
function setLanguage(lang) {
  root.lang = lang
  for (const [element, key, ja, en] of translations) element[key] = lang === 'ja' ? ja : en
  for (const link of localizedShots) {
    link.href = link.href.replace(/-(ja|en)\./, '-' + lang + '.')
    link.querySelector('img').src = link.href
  }
  for (const link of document.querySelectorAll('.shot')) {
    const label = lang === 'ja' ? '拡大する' : 'Enlarge'
    link.title = label
    link.setAttribute('aria-label', label + ' — ' + link.querySelector('img').alt)
  }
  for (const button of document.querySelectorAll('.demo-title button')) {
    button.title = button.querySelector('.sr-only').textContent
  }
}

language.addEventListener('click', () => setLanguage(root.lang === 'ja' ? 'en' : 'ja'))

function openTip(id) {
  const tip = document.getElementById(id)
  tip.open = true
  tip.scrollIntoView({block: 'center'})
}

for (const field of document.querySelectorAll('.url-row input')) {
  field.addEventListener('click', () => field.select())
}
for (const button of document.querySelectorAll('[data-copy]')) {
  const field = document.getElementById(button.dataset.copy)
  const tip = field.closest('details')
  const hint = tip.querySelector('.copy-hint')
  const label = button.querySelector('span')
  const original = label.textContent
  let reset
  button.addEventListener('click', async () => {
    try {
      await navigator.clipboard.writeText(field.value)
      hint.hidden = true
      label.textContent = root.lang === 'ja' ? 'コピー済み' : 'Copied'
      clearTimeout(reset)
      reset = setTimeout(() => {
        label.textContent = root.lang === 'ja' ? original : label.dataset.en
      }, 2200)
    } catch {
      hint.hidden = false
      openTip(tip.id)
      field.focus({preventScroll: true})
      field.select()
    }
  })
}

setLanguage(navigator.language.toLowerCase().startsWith('ja') ? 'ja' : 'en')

// Keep the marked area visible at full size even on narrow phones.
if (viewer.showModal) {
  const full = viewer.querySelector('.full')
  for (const link of document.querySelectorAll('.shot')) {
    link.addEventListener('click', event => {
      if (event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return
      event.preventDefault()
      const source = link.querySelector('img')
      const image = source.cloneNode()
      image.loading = 'eager'
      const frame = document.createElement('div')
      frame.className = link.className
      frame.append(image)
      full.replaceChildren(frame)
      document.querySelector('#caption').textContent = (link.matches('.editor') ? 'Geniro → VRCQ  ·  ' : '') + source.alt
      viewer.showModal()
      full.scrollTop = 0
      if (link.closest('#use')) {
        // Keep the marked control in view when a phone shows only part of a screenshot.
        const mark = getComputedStyle(frame, '::after')
        full.scrollLeft = parseFloat(mark.left) - Math.max(24, (full.clientWidth - parseFloat(mark.width)) / 2)
      } else {
        full.scrollLeft = link.matches('.osc') ? 0 : full.scrollWidth
      }
    })
  }
  viewer.querySelector('button').addEventListener('click', () => viewer.close())
  viewer.addEventListener('click', event => {
    if (event.target === viewer) viewer.close()
  })
}

// Both apps use the same registered vcc:// handler. The switch only changes the guide.
document.querySelector('#reopen').href = addRepo.href
// BOOTH links to /add/. Consume the fragment before launching so refresh never reopens the app.
if (location.hash === '#add') {
  history.replaceState(null, '', location.pathname + location.search)
  addRepo.click()
} else if (location.hash === '#ndmf' || location.hash === '#manual') {
  openTip(location.hash.slice(1))
}

// The two outfits share the same camera and rig. Each arm sheet contains
// 25 Unity renders, arranged in a 5 × 5 grid from hand down to hand up.
const demo = document.querySelector('.demo')
const canvas = demo.querySelector('canvas')
const layers = Object.fromEntries([...canvas.querySelectorAll('img')].map(img => [img.dataset.layer, img]))
const jacket = demo.querySelector('#jacket')
const height = demo.querySelector('#height')
const hand = demo.querySelector('.hand')
const output = demo.querySelector('output')
// Palm positions projected by the Unity camera, in thousandths of the frame.
const palms = [
  [697,838], [713,823], [728,806], [743,787], [757,765],
  [769,742], [780,716], [790,690], [797,661], [802,632],
  [805,603], [806,574], [804,546], [801,519], [796,494],
  [789,471], [782,449], [774,429], [765,410], [756,393],
  [746,378], [736,364], [726,352], [715,340], [705,330]
]

function paintDemo() {
  const frame = height.valueAsNumber
  const [x, y] = palms[frame]
  const percent = Math.round(frame * 100 / height.max) + '%'
  hand.style.left = x / 10 + '%'
  hand.style.top = y / 10 + '%'
  height.style.setProperty('--progress', percent)
  height.setAttribute('aria-valuetext', percent)
  output.value = percent

  drawAvatar(canvas, frame, jacket.checked, demo.querySelector('[name=expression]:checked').value)
}

function drawAvatar(target, frame, wearJacket, expression) {
  const context = target.getContext('2d')
  const {base, sleeve, arm} = layers
  if (!context || !base.naturalWidth) return
  context.clearRect(0, 0, target.width, target.height)
  context.drawImage(base, 0, wearJacket ? 720 : 0, 800, 720, 0, 0, 800, 720)
  const sheet = wearJacket ? sleeve : arm
  if (sheet.naturalWidth) {
    // Clear the default raised arm before drawing a different transparent pose.
    context.clearRect(360, 144, 440, 576)
    context.drawImage(sheet, frame % 5 * 440, Math.floor(frame / 5) * 576, 440, 576, 360, 144, 440, 576)
  }
  const face = layers[expression]
  if (face?.naturalWidth) {
    // Only copy the eyes and mouth. The full face sprite includes the neckline without the bolero.
    context.drawImage(face, 28, 32, 116, 52, 260, 176, 116, 52)
    context.drawImage(face, 68, 88, 36, 36, 300, 232, 36, 36)
  }
  target.classList.add('ready')
}

// Keep the hand and controls fixed while the scenery follows the viewer.
const scene = demo.querySelector('.scene')
const reducedMotion = matchMedia('(prefers-reduced-motion: reduce)')
function centerView() {
  scene.style.removeProperty('--look-x')
  scene.style.removeProperty('--look-y')
}
canvas.addEventListener('pointermove', event => {
  if (!event.isPrimary || reducedMotion.matches) return
  const x = Math.max(-.5, Math.min(.5, event.offsetX / canvas.clientWidth - .5))
  const y = Math.max(-.5, Math.min(.5, event.offsetY / canvas.clientHeight - .5))
  scene.style.setProperty('--look-x', 5 * x + '%')
  scene.style.setProperty('--look-y', 2.6 * y + '%')
})
scene.addEventListener('pointerleave', centerView)
scene.addEventListener('pointercancel', centerView)

// In the guide, the app screenshot and the VRChat preview share one switch.
// The demo above selects a topic, but keeps its own outfit and arm position.
const examples = document.querySelector('.examples')
const game = document.querySelector('.game-view')
const preview = game.querySelector('canvas')
const action = game.querySelector('#preview-action')
let poseFrame = 0
let poseAnimation

function paintExample() {
  const topic = examples.querySelector('input:checked').value
  const expression = topic === 'expression' && action.checked ? 'smile' : 'neutral'
  drawAvatar(preview, poseFrame, topic === 'object' && action.checked, expression)
}

function updateExample() {
  cancelAnimationFrame(poseAnimation)
  const posing = examples.querySelector('[value=pose]').checked
  const end = posing && action.checked ? 24 : 0
  const start = poseFrame
  if (!posing || reducedMotion.matches || start === end) {
    poseFrame = end
    paintExample()
    return
  }

  const begin = performance.now()
  function moveArm(now) {
    const t = Math.min(1, Math.max(0, (now - begin) / 600))
    poseFrame = Math.round(start + (end - start) * t * t * (3 - 2 * t))
    paintExample()
    if (t < 1) poseAnimation = requestAnimationFrame(moveArm)
  }
  poseAnimation = requestAnimationFrame(moveArm)
}

function changeTopic() {
  action.checked = true
  updateExample()
}

examples.addEventListener('change', changeTopic)
action.addEventListener('change', updateExample)
game.hidden = false
updateExample()

function showDemo(example) {
  demo.classList.toggle('moved', height.value !== height.defaultValue)
  const topic = examples.querySelector('[value="' + example + '"]')
  if (!topic.checked) {
    topic.checked = true
    changeTopic()
  }
  paintDemo()
}
for (const image of Object.values(layers)) {
  image.addEventListener('load', paintDemo)
  image.addEventListener('load', paintExample)
}
demo.addEventListener('input', event => {
  showDemo(event.target === jacket ? 'object' : event.target === height ? 'pose' : 'expression')
})
paintDemo()

// Keep the grab point under the pointer even when the arm moves sideways.
for (const handle of [hand, demo.querySelector('.drag-hint')]) {
  let startY, startPalm, startFrame
  handle.addEventListener('pointerdown', event => {
    if (!event.isPrimary || event.button !== 0) return
    handle.setPointerCapture(event.pointerId)
    startFrame = height.valueAsNumber
    startY = event.clientY
    startPalm = palms[startFrame][1]
  })
  handle.addEventListener('pointermove', event => {
    if (!handle.hasPointerCapture(event.pointerId)) return
    const target = startPalm + (event.clientY - startY) * 1000 / canvas.clientHeight
    const frame = palms.findIndex((point, i) => i === palms.length - 1 || target >= (point[1] + palms[i + 1][1]) / 2)
    if (frame === height.valueAsNumber) return
    height.valueAsNumber = frame
    showDemo('pose')
  })
  handle.addEventListener('pointerup', event => {
    if (!handle.hasPointerCapture(event.pointerId)) return
    if (Math.abs(event.clientY - startY) < 3 && height.valueAsNumber === startFrame) {
      height.value = startFrame > 12 ? height.min : height.max
      showDemo('pose')
    }
  })
}

// Only the title bar moves the window. Keep the whole panel inside the hero
// so its reset button stays reachable after a resize or a section expands.
const panel = demo.querySelector('.demo-menu')
const titlebar = panel.querySelector('#move-demo')
const controls = panel.querySelector('#controls')
const fold = panel.querySelector('#fold-demo')
const hero = demo.closest('.hero')
let offsetX = 0
let offsetY = 0
let drag

function positionPanel(x, y) {
  const area = hero.getBoundingClientRect()
  const box = panel.getBoundingClientRect()
  const originX = box.left - offsetX
  const originY = box.top - offsetY
  offsetX = Math.round(Math.max(area.left + 8, Math.min(originX + x, area.right - box.width - 8)) - originX)
  offsetY = Math.round(Math.max(area.top + 8, Math.min(originY + y, area.bottom - box.height - 8)) - originY)
  panel.style.translate = offsetX + 'px ' + offsetY + 'px'
}

titlebar.addEventListener('pointerdown', event => {
  if (!event.isPrimary || event.button !== 0) return
  titlebar.setPointerCapture(event.pointerId)
  drag = { x: event.clientX, y: event.clientY, left: offsetX, top: offsetY, moved: false }
})
titlebar.addEventListener('pointermove', event => {
  if (!titlebar.hasPointerCapture(event.pointerId)) return
  const dx = event.clientX - drag.x
  const dy = event.clientY - drag.y
  if (!drag.moved && Math.hypot(dx, dy) < 4) return
  drag.moved = true
  positionPanel(drag.left + dx, drag.top + dy)
})
titlebar.addEventListener('click', event => {
  if (event.detail && drag?.moved) return
  if (offsetX || offsetY) positionPanel(0, 0)
  else if (panel.offsetWidth > demo.offsetWidth / 2) positionPanel(0, -canvas.clientHeight)
  else positionPanel(demo.clientWidth - panel.offsetWidth, 0)
})
titlebar.addEventListener('keydown', event => {
  const step = event.shiftKey ? 40 : 10
  const movement = {
    ArrowUp: [0, -step], ArrowDown: [0, step], ArrowLeft: [-step, 0], ArrowRight: [step, 0],
    Home: [-offsetX, -offsetY]
  }[event.key]
  if (!movement) return
  event.preventDefault()
  positionPanel(offsetX + movement[0], offsetY + movement[1])
})
function expandPanel(expanded) {
  controls.hidden = !expanded
  fold.setAttribute('aria-expanded', String(expanded))
}
fold.addEventListener('click', () => expandPanel(controls.hidden))
demo.querySelector('#reset-demo').addEventListener('click', () => {
  centerView()
  expandPanel(true)
  for (const group of controls.querySelectorAll('details')) group.open = true
  demo.querySelector('[value=smile]').checked = true
  jacket.checked = false
  height.value = height.defaultValue
  showDemo('expression')
  positionPanel(0, 0)
})
const bounds = new ResizeObserver(() => positionPanel(offsetX, offsetY))
bounds.observe(hero)
bounds.observe(panel)
