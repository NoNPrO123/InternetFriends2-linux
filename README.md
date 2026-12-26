# Internet Friends 2 — Linux Launcher

Нативный Linux-порт лаунчера `InternetFriends2.exe` (C# / WinForms + CmlLib.Core), переписанный на **C# .NET 10 + Avalonia UI** с сохранением основной логики оригинала.

## Возможности

- Онлайн-вход через Microsoft/Minecraft Java (`CmlLib.Core.Auth.Microsoft`).
- Офлайн-профиль с проверкой ника `3–16` символов `[A-Za-z0-9_]`.
- Загрузка и проверка `manifest-v2.json`, поддержка полного пакета и delta-патча.
- Установка Minecraft и Fabric Loader через `CmlLib.Core`.
- Установка `.mrpack`: моды, конфиги, overrides, безопасная проверка путей.
- Запуск Minecraft с выбором памяти и Java, логирование вывода игры.
- Настройки: папка игры, путь к Java, память, поведение после установки/запуска.
- Экспорт логов в ZIP, открытие папки логов.
- Собственный интерфейс Avalonia: фон, снежинки, стеклянная панель, профиль, статус, прогресс.

## Структура

```
src/
  Launcher.Core/            модели, пути, хеши, интерфейсы
  Launcher.Infrastructure/  API лаунчера, mrpack, CmlLib, настройки, авторизация
  Launcher.App/             Avalonia UI
  Launcher.Tests/           консольные тесты ядра
tools/
  env.sh                    окружение .NET 10
  extract_bundle.py         распаковка .NET single-file bundle
  build-release.sh          сборка self-contained Linux-бинарника
  install.sh                установка в ~/.local
packaging/
  internetfriends2.desktop
decompiled/                 декомпилированный оригинал (эталон)
extracted/                  распакованный single-file bundle
dist/linux-x64/             собранный Linux-бинарник
```

## Сборка

Требуется .NET SDK 10 (устанавливается локально в `~/.dotnet10`):

```bash
./tools/build-release.sh
```

Результат: `dist/linux-x64/InternetFriends2`.

## Запуск

```bash
./dist/linux-x64/InternetFriends2
```

Или установка в `~/.local`:

```bash
./install.sh
~/.local/bin/InternetFriends2
```

## Публикация на GitHub

1. Создайте пустой репозиторий на GitHub, например `username/internetfriends2-linux`.
2. Замените `NoNPrO123/InternetFriends2-linux` в `install.sh` и `IF2_REPO` при необходимости.
3. Залейте исходники:

```bash
git init
git add .
git commit -m "Linux port of Internet Friends 2 launcher"
git branch -M main
git remote add origin https://github.com/NoNPrO123/InternetFriends2-linux.git
git push -u origin main
```

4. Сделайте релиз — GitHub Actions сам соберёт архив и прикрепит его:

```bash
git tag v1.0.0
git push origin v1.0.0
```

5. После публикации релиза установка одной командой:

```bash
curl -fsSL https://raw.githubusercontent.com/NoNPrO123/InternetFriends2-linux/main/install.sh | bash
```

Или с явным указанием репозитория:

```bash
curl -fsSL https://raw.githubusercontent.com/NoNPrO123/InternetFriends2-linux/main/install.sh | IF2_REPO=NoNPrO123/InternetFriends2-linux bash
```

> Для работы ссылки `releases/latest/download/...` нужен хотя бы один опубликованный тег `v*`. До этого используйте локальную установку `./install.sh`.

## Данные

По аналогии с оригиналом данные хранятся в `~/.local/share/InternetFriends2` (или `$XDG_DATA_HOME/InternetFriends2`):

- `settings.json`
- `nickname.txt`
- `cml_accounts.json`
- `if2-current.mrpack`
- `game/` — выбранная папка игры по умолчанию
- `game-launch.log`

## Тесты

```bash
. tools/env.sh
dotnet run --project src/Launcher.Tests -c Release
```

## Отличия от Windows-версии

- UI переписан на Avalonia (кроссплатформенный аналог WinForms).
- Используются Linux-пути через XDG и `xdg-open`.
- Автообновление `.exe` из оригинала отключено: обновление лаунчера на Linux выполняется пересборкой/пакетным менеджером.
- Запуск Java и Minecraft выполняется через кроссплатформенный `CmlLib.Core`; при желании можно указать путь к `java` вручную.
