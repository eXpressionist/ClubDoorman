# Ветка side

Общие файлы сборки и развёртывания берём из `main`, настройки форка храним отдельно:

- `.github/workflows/dotnet.yml` — workflow из `main` без изменений.
- `.github/workflows/dotnet-side.yml` — сборка `side` и публикация образа форка.
  Версия SDK берётся из `ClubDoorman/ClubDoorman.csproj`, поэтому переход `main` на новую .NET подхватывается автоматически.
- `docker-compose.yml.example` — общий compose из `main`.
- `docker-compose.side.yml` — override с образом форка, каталогом данных и дополнительными переменными.
- `scripts/backup-data.py` — ручной бэкап каталога данных.
- `.env.sample` — общие настройки из `main`. Примеры дополнительных переменных собраны в `.env.side.sample`.
- `ClubDoorman/Config.Side.cs` — чтение дополнительных переменных из окружения.
- `ClubDoorman/CaptchaManager.Welcome.cs` — текст приветствия после капчи.
- `ClubDoorman.Test/MessageProcessorMlOverrideTests.JoinCaptcha.cs` — сценарии капчи при входе и их настройки окружения.

## Развёртывание

Из корня репозитория, с настройками в `.env`:

```sh
docker compose --env-file .env -f docker-compose.yml.example -f docker-compose.side.yml pull
docker compose --env-file .env -f docker-compose.yml.example -f docker-compose.side.yml up -d
```

В `.env` можно добавить нужные переменные из `.env.side.sample`, подставив ID своих чатов.

| Переменная | Назначение |
| --- | --- |
| `DOORMAN_CHANNELS_IGNORE_REPORT` | ID каналов через запятую, сообщения которых не нужно репортить как «сообщение от канала». Остальные проверки действуют. |
| `DOORMAN_CAPTCHA_DISCUSSION_ENABLE` | ID групп через запятую, в которых капча нужна даже при привязке к каналу. По умолчанию связанные группы пропускаются. `DOORMAN_CAPTCHA_DISABLE` имеет приоритет. |
| `DOORMAN_WELCOME_CHAT_ID` | ID чата для личного приветствия про пробежки после успешной капчи; без настройки приветствие отключено. |

Для капчи в Mikkeller Running Club Tbilisi добавьте в `.env`:

```dotenv
DOORMAN_CAPTCHA_DISCUSSION_ENABLE=-1001547442508
```

После обновления образа пересоздайте контейнер командой `up -d`, указанной выше.
Доверенные пользователи и участники Клуба по-прежнему проходят без капчи.
В логах отмечаются отправка капчи и пропуск из-за привязки к каналу или `DOORMAN_CAPTCHA_DISABLE`.

## Резервная копия данных

На сервере из корня репозитория запустите скрипт через Python 3 от пользователя с доступом к каталогу данных.
По умолчанию скрипт берёт данные из `/home/ClubDoorman/data` и печатает полный путь к готовому архиву в `~/clubdoorman-backups`.

```sh
python3 scripts/backup-data.py
```

Если пути отличаются, укажите их явно.

```sh
python3 scripts/backup-data.py --data-dir /path/to/data --output-dir /path/to/backups
```

В архиве будет каталог `data/` со снимком SQLite `app.db` и остальными файлами каталога, включая `offset.txt`.
Снимок включает подтверждённые записи из WAL и проходит проверку SQLite. Бот может продолжать работать во время копирования.

На своём компьютере подставьте в команду адрес сервера и путь, который напечатал скрипт.

```sh
scp user@server:/path/to/clubdoorman-ARCHIVE.tar.gz .
```

Для проверки состава архива используйте `tar -tzf clubdoorman-ARCHIVE.tar.gz`.
Для восстановления остановите бота, распакуйте архив в отдельный каталог и замените каталог, подключённый к `/app/data`, на распакованный `data/`. Проверьте права доступа контейнера к восстановленному каталогу перед запуском.

## Обновление из main

`.gitattributes` и `.editorconfig` задают LF, как в `main`. При первом обновлении после перехода `main` на LF
использован `git merge -Xrenormalize`: Git нормализовал общий предок перед сравнением файлов.
Переход сохранён в merge-коммите; дальше достаточно обычного слияния:

```sh
git fetch upstream
git merge upstream/main
```

При изменении капчи в обеих ветках проверьте отдельно капчу при входе, при сообщении только из эмодзи и при отправке подозрительного стикера.
