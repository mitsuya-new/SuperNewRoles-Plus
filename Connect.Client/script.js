let connecting = false;

function isMobileDevice() {
  return /Android|webOS|iPhone|iPad|iPod|BlackBerry|IEMobile|Opera Mini/i.test(navigator.userAgent);
}

function showResult(message) {
  document.getElementById('connecting-screen').style.display = 'none';
  document.getElementById('error-screen').style.display = 'block';
  document.getElementById('error-text').textContent = message;
}

async function connectToServer() {
  if (connecting) return;
  const parameters = new URLSearchParams(window.location.search);
  if (!['serverIP', 'serverPort', 'serverType', 'gameID'].every(key => parameters.has(key) && parameters.get(key))) {
    showResult('SuperNewRoles+でコピーした招待URLを開いてください。');
    return;
  }
  connecting = true;
  const controller = new AbortController();
  const timeout = setTimeout(() => controller.abort(), 20000);
  document.getElementById('connecting-screen').style.display = 'block';
  document.getElementById('error-screen').style.display = 'none';
  try {
    const response = await fetch(`http://localhost:49152/joinGame?${parameters}`, {
      mode: 'cors', credentials: 'omit', cache: 'no-store', signal: controller.signal
    });
    const message = await response.text();
    showResult(response.ok && message === '接続しました。' ? 'ルームに接続しました。' : message || `接続できませんでした（HTTP ${response.status}）。`);
  } catch (error) {
    showResult(error.name === 'AbortError'
      ? '接続がタイムアウトしました。Among Usを起動してから再試行してください。'
      : 'SuperNewRoles+を導入したAmong Usを起動してください。ブラウザーにローカルネットワークへの接続許可が表示された場合は許可してください。');
  } finally {
    clearTimeout(timeout);
    connecting = false;
  }
}

function createStarBackground() {
  // 星を生成
  const starContainer = document.getElementById('starBackground');
  // DocumentFragment を使用して再描画回数を軽減
  const starFragment = document.createDocumentFragment();

  // 100個の星を生成して配置
  for (let i = 0; i < 100; i++) {
    const star = document.createElement('div');
    const size = Math.random() * 2 + 1;
    const top = `${Math.random() * 100}%`;
    const left = `${Math.random() * 100 - 40}%`;
    const duration = `${Math.random() * 40 + 20}s`;
    const delay = `-${Math.random() * 40}s`;

    star.classList.add('star');
    star.style.width = `${size}px`;
    star.style.height = `${size}px`;
    star.style.top = top;
    star.style.left = left;
    star.style.animationDelay = `${Math.random() * 5}s, ${delay}`;
    star.style.animationDuration = `3s, ${duration}`;
    star.style.animationName = 'twinkle, moveRight';
    star.style.animationIterationCount = 'infinite, infinite';
    star.style.animationDirection = 'alternate, normal';
    star.style.animationTimingFunction = 'ease-in-out, linear';

    // DocumentFragment に追加
    starFragment.appendChild(star);
  }
  // 一度に DOM に追加して再描画回数を軽減
  starContainer.appendChild(starFragment);
}

document.addEventListener('DOMContentLoaded', () => {
  createStarBackground();
  const mobile = isMobileDevice();
  document.getElementById('mobile-message').style.display = mobile ? 'block' : 'none';
  document.getElementById('pc-content').style.display = mobile ? 'none' : 'block';
  document.querySelector('.retry-button').addEventListener('click', connectToServer);
  if (!mobile) connectToServer();
});