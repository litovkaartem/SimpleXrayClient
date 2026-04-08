# Simple Xray Client

Минимальный клиент для **Windows** с графическим окном: вставляешь **VLESS**-ссылку (`vless://…`), выбираешь сетевой интерфейс и подключаешься. Внутри используется [Xray-core](https://github.com/XTLS/Xray-core) в режиме **TUN** (как в мобильных VPN-клиентах).

## Требования

- Windows 10/11 (x64)
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)
- Права **администратора** (нужны для виртуального адаптера и системных маршрутов)

## Сборка из исходников

Нужен [.NET SDK](https://dotnet.microsoft.com/download) 10+. Из **корня** репозитория:

```powershell
.\publish.ps1
```

Либо вручную:

```powershell
dotnet publish .\SimpleXrayClient\SimpleXrayClient.csproj -c Release -r win-x64 --self-contained false -o dist
```

Готовые файлы появятся в **`dist/`** (папка создаётся при сборке).

## Что положить рядом с `SimpleXrayClient.exe`

Скачайте архив для Windows с [релизов Xray-core](https://github.com/XTLS/Xray-core/releases) (например [Xray-windows-64.zip](https://github.com/XTLS/Xray-core/releases/download/v26.3.27/Xray-windows-64.zip)) и распакуйте в ту же папку, что и клиент:

| Файл | Назначение |
|------|------------|
| `xray.exe` | Ядро |
| `wintun.dll` | Виртуальный сетевой адаптер (TUN) |
| `geoip.dat` | Правила маршрутизации `geoip:private` |

Обычно все три есть в архиве. Без них клиент не запустит подключение.

## Запуск

1. Скопируйте в одну папку: `SimpleXrayClient.exe`, `xray.exe`, `wintun.dll`, `geoip.dat`.
2. Запустите **`SimpleXrayClient.exe` от имени администратора** (ПКМ → «Запуск от имени администратора»).
3. Вставьте полную строку подключения **`vless://…`**.
4. Выберите **реальный** интернет-интерфейс (Wi‑Fi или Ethernet).
5. Нажмите **«Подключить»**. Для отключения — **«Отключить»** или закройте окно.

## Поддерживаемые ссылки

Ожидается стандартная share-ссылка VLESS с параметрами в query (как в V2RayTun / v2rayNG). Сейчас конфиг собирается для типичных комбинаций **`reality`** + **`xhttp`** и базового **`tls`** / **`tcp`**. Другие транспорты (например `ws`, `grpc`) в билдере могут быть не реализованы — при необходимости расширяйте `XrayConfigBuilder.cs`.
