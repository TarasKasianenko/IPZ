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
    touch .venv/.requirements.stamp
    trap - ERR
# Оновлюємо залежності лише коли змінився requirements.txt, щоб не затримувати старт без мережі.
elif [ requirements.txt -nt .venv/.requirements.stamp ]; then
    if command -v uv >/dev/null; then
        uv pip install -q --python .venv/bin/python -r requirements.txt && touch .venv/.requirements.stamp || true
    else
        .venv/bin/pip install -q -r requirements.txt && touch .venv/.requirements.stamp || true
    fi
fi

exec .venv/bin/python tracker.py --show "$@"
