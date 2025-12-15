# Запуск проекта с Docker

## Быстрый старт

### 1. Сборка и запуск всех компонентов

```bash
docker-compose up --build
```

Эта команда:
- Соберёт образы для координатора и воркеров
- Запустит координатор на порту 5000
- Запустит 6 воркеров на портах 6001–6006
- Настроит сеть между всеми компонентами

### 2. Проверка работоспособности

**Координатор:**
```bash
curl http://localhost:5000/api/Coordinator/health
```

**Воркеры:**
```bash
curl http://localhost:6001/api/Computation/health
curl http://localhost:6002/api/Computation/health
curl http://localhost:6003/api/Computation/health
```

**Список воркеров:**
```bash
curl http://localhost:5000/api/Coordinator/workers
```

### 3. Использование

После запуска Docker контейнеров:

**WPF клиент (только Windows)**
1. Запустите клиентское приложение:
   ```bash
   dotnet run --project SLAU.Client
   ```
2. В клиенте нажмите "Получить воркеры"
3. Загрузите матрицу и свободные члены или сгенерируйте случайную систему
4. Нажмите "Решить (Распределённый метод)"

## Структура Docker

### Координатор (coordinator)
- Порт: 5000
- Роль: Координация распределённых вычислений
- API: `/api/Coordinator/*`

### Воркеры (worker1, worker2, worker3)
- Порты: 6001, 6002, 6003
- Роль: Выполнение вычислений
- API: `/api/Computation/*`

## Управление контейнерами

### Остановка
```bash
docker-compose down
```

### Просмотр логов
```bash
# Все сервисы
docker-compose logs -f

# Конкретный сервис
docker-compose logs -f coordinator
docker-compose logs -f worker1
```

### Перезапуск сервиса
```bash
docker-compose restart worker1
```

### Добавление дополнительных воркеров

Отредактируйте `docker-compose.yml` и добавьте новый сервис:

```yaml
  worker4:
    build:
      context: .
      dockerfile: SLAU.Worker/Dockerfile
    container_name: slaue-worker-4
    ports:
      - "6004:6004"
    networks:
      - slaue-network
    environment:
      - ASPNETCORE_ENVIRONMENT=Development
      - WORKER_PORT=6004
      - COORDINATOR_URL=http://coordinator:5000
      - HOSTNAME=worker4
    command: ["dotnet", "SLAU.Worker.dll", "6004"]
    depends_on:
      coordinator:
        condition: service_healthy
```

Затем запустите:
```bash
docker-compose up -d worker4
```

## Автоматическая регистрация воркеров

Каждый воркер при старте сам регистрируется на координаторе (см. `SLAU.Worker/Program.cs`). Если координатор ещё не готов, воркер повторяет попытку с экспоненциальной задержкой, поэтому запуск по `docker-compose up` не требует дополнительных скриптов.

## Troubleshooting

### Проблема: Воркеры не регистрируются

1. Проверьте, что координатор запущен:
   ```bash
   docker-compose ps
   ```

2. Проверьте логи:
   ```bash
   docker-compose logs coordinator
   docker-compose logs worker1
   ```

3. Убедитесь, что сеть настроена правильно:
   ```bash
   docker network inspect kursachrenata_slaue-network
   ```

### Проблема: Порты заняты

Измените порты в `docker-compose.yml` или остановите другие приложения, использующие эти порты.

### Проблема: Ошибки сборки

Убедитесь, что все файлы проекта на месте:
```bash
dotnet build SLAU.Solution.sln
```

