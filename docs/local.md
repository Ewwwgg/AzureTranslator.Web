# Локальний режим

Це справжній нейронний переклад без Azure, а не тестові словникові відповіді. Підтримуються **англійська ↔ українська**; для інших мов потрібен Azure. Для локального використання потрібні Python 3.12 (x64), приблизно 450 МіБ вільного місця та інтернет лише для встановлення бібліотек і початкового завантаження ваг. Після підготовки API виконує розпізнавання мови та переклад цілком локально.

## Запуск

З кореня репозиторію:

```powershell
python -m venv .venv
.\.venv\Scripts\Activate.ps1
python -m pip install -r local/requirements.txt
python local/translator.py --setup
python local/translator.py --serve
```

Для Bash замініть команду активації на `source .venv/bin/activate`. API слухає тільки `http://127.0.0.1:8766`. У робочій мережі не відкривайте цей навчальний сервер зовнішнім клієнтам. Запустіть MVC в іншому терміналі за кроками з [README](../README.md).

- `GET /health` перевіряє, що моделі завантажені в пам’ять.
- `POST /translate` приймає JSON `{"text":"Good morning! I am learning to translate text.","source":null,"target":"uk"}`. Для явного вибору вкажіть `"source":"en"` або `"source":"uk"`.
- У відповіді `text` містить переклад. `detectedLanguage` і `score` повертаються при автовизначенні; оцінка розпізнавання може бути відсутня. Це не оцінка якості перекладу. Для коротких, схожих чи змішаних мовою фраз автовизначення може не спрацювати. Тоді виберіть вихідну мову самостійно.
- Локальна фільтрація ненормативної лексики виконується у MVC за обмеженим словником; це не хмарний фільтр Azure.

## Моделі та ліцензії

Джерело даних — [офіційний індекс Argos Translate](https://github.com/argosopentech/argospm-index/blob/main/index.json). Англійська → українська використовує модель `translate-en_uk-1_4`, українська → англійська — `translate-uk_en-1_9`. Команда `--setup` звіряє SHA-256 архівів із [маніфестом](../local/models.json) перед розпакуванням. Ваги зберігаються поза репозиторієм у `~/.cache/AzureTranslator.Web`; шлях можна перевизначити змінною `TRANSLATOR_MODEL_DIR`.

[Роз’яснення розробника Argos](https://github.com/argosopentech/argos-translate/issues/533) посилається на MIT/CC0 для пакетів Argos. README пакета `uk_en` окремо атрибутує первинну модель OPUS-MT (Jörg Tiedemann і Santhosh Thottingal) під CC BY 4.0. README обох авторських пакетів зберігаються під час розпакування, з джерелами даних і атрибуціями. У Git ваги не публікуються. Для інференсу використано [CTranslate2](https://github.com/OpenNMT/CTranslate2), для токенізації — [SentencePiece](https://github.com/google/sentencepiece), для визначення мови — [langdetect](https://github.com/Mimino666/langdetect).
