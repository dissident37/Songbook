// Автопрокрутка текста песни: пуск/пауза и скорость 1–10, скорость запоминается для каждой песни
(function () {
    // Скорость в пикселях в секунду; уровень 5 — примерно строка с аккордами за 4–5 секунд
    var SPEEDS = [4, 5.5, 7, 9, 11.5, 15, 19, 25, 33, 43];
    var DEFAULT_LEVEL = 5;

    var bar = document.getElementById('autoscroll');
    var songText = document.querySelector('.song-text');
    if (!bar || !songText) return;

    var toggle = bar.querySelector('.autoscroll-toggle');
    var slower = bar.querySelector('.autoscroll-slower');
    var faster = bar.querySelector('.autoscroll-faster');
    var levelText = bar.querySelector('.autoscroll-level');
    var storageKey = 'sb-scroll-speed-' + bar.dataset.songId;

    var level = loadLevel();
    var running = false;
    var touching = false;
    var frame = 0;
    var lastTime = 0;
    var position = 0;   // точная позиция: браузер может округлять scrollY до целых пикселей
    var lastScrollY = 0;
    var wakeLock = null;

    function loadLevel() {
        var saved = NaN;
        try {
            saved = parseInt(localStorage.getItem(storageKey), 10);
        } catch (e) {
            // Хранилище недоступно: берём скорость по умолчанию
        }
        return saved >= 1 && saved <= SPEEDS.length ? saved : DEFAULT_LEVEL;
    }

    function setLevel(value) {
        level = Math.min(Math.max(value, 1), SPEEDS.length);
        try {
            localStorage.setItem(storageKey, String(level));
        } catch (e) {
            // Хранилище недоступно: скорость действует до перезагрузки страницы
        }
        render();
    }

    function render() {
        toggle.textContent = running ? toggle.dataset.labelPause : toggle.dataset.labelStart;
        bar.classList.toggle('is-running', running);
        levelText.textContent = String(level);
        slower.disabled = level === 1;
        faster.disabled = level === SPEEDS.length;
    }

    // Мгновенно: Bootstrap включает плавную прокрутку, а она мешает двигать страницу покадрово
    function scrollToY(y) {
        window.scrollTo({ top: y, behavior: 'instant' });
        lastScrollY = window.scrollY;
    }

    // Последняя строка песни уже видна над панелью
    function atEnd() {
        return songText.getBoundingClientRect().bottom <= bar.getBoundingClientRect().top;
    }

    function step(time) {
        if (!running) return;

        // После паузы в отрисовке (другая вкладка) не прыгаем вперёд
        var seconds = Math.min(time - lastTime, 100) / 1000;
        lastTime = time;

        // Пользователь прокрутил сам — продолжаем с нового места
        if (touching || Math.abs(window.scrollY - lastScrollY) > 1) {
            position = lastScrollY = window.scrollY;
        }
        if (!touching) {
            if (atEnd()) {
                stop();
                return;
            }
            position += SPEEDS[level - 1] * seconds;
            scrollToY(position);
        }
        frame = requestAnimationFrame(step);
    }

    function start() {
        // Песня закончилась — играем с начала
        if (atEnd()) scrollToY(window.scrollY + songText.getBoundingClientRect().top - 16);

        running = true;
        position = lastScrollY = window.scrollY;
        lastTime = performance.now();
        frame = requestAnimationFrame(step);
        keepScreenOn();
        render();
    }

    function stop() {
        running = false;
        cancelAnimationFrame(frame);
        if (wakeLock) {
            wakeLock.release();
            wakeLock = null;
        }
        render();
    }

    // Чтобы экран телефона не гас во время игры (работает только по HTTPS)
    function keepScreenOn() {
        if (!navigator.wakeLock) return;
        navigator.wakeLock.request('screen').then(function (lock) {
            if (running && !wakeLock) wakeLock = lock;
            else lock.release();
        }).catch(function () {
            // Браузер отказал, например из-за экономии заряда: прокрутка работает и так
        });
    }

    // Песня целиком помещается на экране — прокручивать нечего
    function updateVisibility() {
        bar.hidden = false;
        var fits = songText.offsetHeight <= window.innerHeight - bar.offsetHeight - 32;
        if (fits && running) stop();
        bar.hidden = fits;
    }

    toggle.addEventListener('click', function () {
        if (running) stop();
        else start();
    });
    slower.addEventListener('click', function () { setLevel(level - 1); });
    faster.addEventListener('click', function () { setLevel(level + 1); });

    function onTouch(e) { touching = e.touches.length > 0 && !bar.contains(e.target); }
    ['touchstart', 'touchend', 'touchcancel'].forEach(function (type) {
        document.addEventListener(type, onTouch, { passive: true });
    });

    document.addEventListener('visibilitychange', function () {
        // Браузер сам снимает блокировку экрана, когда вкладка скрыта
        if (document.visibilityState !== 'visible' || !running) return;
        wakeLock = null;
        keepScreenOn();
    });

    window.addEventListener('resize', updateVisibility);
    render();
    updateVisibility();
})();
