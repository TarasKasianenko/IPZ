#!/usr/bin/env bash
# Запуск трекера в Linux/macOS: при першому запуску створює віртуальне середовище .venv
# (через uv, якщо він є, інакше стандартним venv) і ставить залежності, потім запускає tracker.py.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")"

# Якщо створення середовища зірвалося, недороблена .venv видаляється, щоб наступний запуск почав спочатку.
if [ ! -x .venv/bin/python ]; then
    trap 'rm -rf .venv' ERR
    if command -v uv >/dev/null; then
        uv venv --python 3.13 .venv
        uv pip install --python .venv/bin/python -r requirements.txt
    else
        python3 -m venv .venv
        .venv/bin/pip install -r requirements.txt
    fi
    trap - ERR
# Середовище вже є: тихо доставляємо залежності, якщо requirements.txt змінився (помилки не зупиняють запуск).
elif command -v uv >/dev/null; then
    uv pip install -q --python .venv/bin/python -r requirements.txt || true
else
    .venv/bin/pip install -q -r requirements.txt || true
fi

exec .venv/bin/python tracker.py --show "$@"
