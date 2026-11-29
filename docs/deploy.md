# Развёртывание API (Docker)

API и база данных запускаются двумя контейнерами через `docker compose`. Подходит для сервера организации, виртуальной машины или облака, где можно запустить Docker.

## Что нужно на сервере
- Docker и Docker Compose (команда `docker compose version` должна работать).
- Открытый входящий порт 8080 (или обратный прокси с HTTPS на 443, который передаёт запросы на порт 8080).
- Доступ по SSH и Git (или копирование папки репозитория).

## Первый запуск
```
git clone <ссылка на репозиторий>
cd IS24_Familiya_V17_HeatAccruals
cp .env.example .env
```
Откройте `.env` и задайте свои значения `POSTGRES_PASSWORD` и `JWT_KEY` (ключ не короче 32 символов). Затем:
```
docker compose up -d --build
```
Проверка: `http://АДРЕС_СЕРВЕРА:8080/health/db` должен вернуть `{"status":"ok","roles":3}`.

## Тестовые данные
Откройте `http://АДРЕС_СЕРВЕРА:8080/swagger`, выполните `POST /dev/seed` (генерация по seed 241704). Логины: `ls-0001`...`ls-0010`, `operator`, `admin`, пароль `Pass123!`.

## Обслуживание
- Логи: `docker compose logs -f api`
- Обновление: `git pull` и `docker compose up -d --build`
- Остановка: `docker compose down` (данные сохраняются в томе `dbdata`)
- Полный сброс базы: `docker compose down -v`
- Резервная копия: `docker compose exec db pg_dump -U postgres heat_accruals > backup.sql`

## Безопасность
- После показа в `docker-compose.yml` поставьте `EnableDocs: "false"` и перезапустите: Swagger и `/dev/seed` отключатся.
- Файл `.env` с паролем и ключом в репозиторий не добавляется.
- При работе через интернет нужен HTTPS (обратный прокси или средства облака).

## Приложение
В `Api.kt` укажите адрес сервера в `BASE_URL` (например, `http://АДРЕС_СЕРВЕРА:8080/` или `https://домен/`) и пересоберите APK.
