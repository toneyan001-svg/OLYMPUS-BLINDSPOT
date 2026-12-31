# BLINDSPOT Audit · Windows x64 · OLYMPUS.AM

**Предварительная версия для одноразового стенда.** Это отдельная, пока неподписанная программа с административной установкой. Не устанавливайте её на рабочие устройства. Проверка на реальной перезагрузке, аудит независимым специалистом и цифровая подпись ещё предстоят. Обычный установщик BLINDSPOT и обычный агент не создают эту службу.

## До входа в систему

Служба предназначена для запуска при старте Windows и продолжает работать после выхода из учётной записи. Она отправляет выбранные события, включая имена, IP-адреса и пути, каждые 30 секунд на один явно подтверждённый локальный приёмник. Интервал отсчитывается после попытки передачи. Приём на главном ПК включается вручную. Правила брандмауэра, права чтения журналов и режим запуска обычного агента не меняются.

1. Подготовьте изолированную Windows x64 с .NET Framework 4.8 и тестовой учётной записью администратора. Используйте только вымышленные данные и отдельное тестовое приглашение. Не копируйте существующие ключи и не запускайте два агента с одним приглашением.
2. Сверьте SHA-256 отдельного BlindSpotService.exe с результатом задания Windows. Сохраните копию инструмента для удаления. На тестовом ПК откройте её от имени администратора и выберите локальный файл приглашения. Проверьте метку, адрес и весь отпечаток по независимому каналу. Отказ оставляет службу неустановленной.
3. После явного подтверждения проверьте службу **BLINDSPOT Audit (OLYMPUS.AM)** в «Службах» Windows. На главном ПК в «Агентах» проверьте статус и доступные источники. У LocalService могут отсутствовать права на Security. Не повышайте права службы автоматически.
4. Для проверки до входа оставьте приём включённым на другом тестовом ПК, перезагрузите стенд и дождитесь новой подтверждённой доставки, пока экран входа остаётся открытым. Сравните время с предыдущим сеансом. Повторите с выключенным приёмом и проверьте доставку очереди после его восстановления.
5. Для остановки откройте «Службы», остановите BlindSpotAudit и отключите автоматический запуск, если нужно. Для удаления снова откройте исходную отдельную копию инструмента от имени администратора. Подтверждение удаляет разрешение и всю неотправленную очередь. Сначала дождитесь доставки. Отзовите приглашение в консоли. Удаление пользовательской программы не удаляет эту отдельную службу.

После смены IP используйте новое тестовое приглашение и отдельную установку после остановки и удаления старой. При сбое установки сохраните защищённую папку и проверьте регистрацию службы. Не отправляйте содержимое профиля в GitHub.

## Implementation and verification

The optional service uses an explicit interactive approval, an automatically started Windows service under LocalService with a service SID, and the existing pinned TLS sender and bounded outbox. The installer targets a fixed directory under Program Files. Administrators and SYSTEM control the executable and approved pairing. The service SID has read/execute access and can modify only the separate State directory. No invitation appears in startup arguments. The administrator-to-service approval uses machine-scope DPAPI and depends on the restricted file ACL for confidentiality. Queue and receipt files use current-user DPAPI under the service identity. State/status.txt contains a UTC timestamp and a short delivery state. The local administrator is trusted.

Build with Windows PowerShell using `./packaging/service.ps1`. The Windows service CI job compiles a second entry point with a synthetic collector and offline transport, tests decline and removal, checks registration and file permissions, interrupts delivery and resumes the queue after an SCM restart. The test executable is excluded from the archive. This checks service behavior under SCM. It does not reboot the runner, certify unattended boot delivery, or establish access to all logs. Use a clean, isolated lab. No external services are needed at runtime.
