# Как выложить SPE 0.3 на GitHub и в CKAN

Всё нужное уже лежит в папке проекта:
- `Release/SimplePlanetEditor-0.3.zip` — архив мода для игроков;
- `LICENSE`, `README.md`, `CHANGELOG.md`, `.gitignore`;
- `SimplePlanetEditor.netkan` — заявка для CKAN.

## Шаг 1. Создать репозиторий (GitHub Desktop)
1. **File → Add local repository…** → выбери папку `Документы\SimplePlanetEditor`.
2. Программа скажет, что это ещё не репозиторий. Нажми **create a repository**.
   - Name: `SimplePlanetEditor`
   - Git ignore: **None**, License: **None** (свои файлы уже есть)
   - **Create repository**
3. Внизу слева в поле Summary напиши `SPE 0.3` → **Commit to main**.
4. Нажми **Publish repository**, **сними галочку «Keep this code private»** → **Publish repository**.

## Шаг 2. Сделать релиз (сайт github.com)
1. Открой `https://github.com/meduciilia/SimplePlanetEditor`.
2. Справа **Releases → Create a new release**.
3. **Choose a tag** → впиши `v0.3` → **Create new tag**.
4. Title: `Simple Planet Editor 0.3 (beta)`.
5. В описание скопируй раздел 0.3 из `CHANGELOG.md` (можно добавить пару слов от себя).
6. Перетащи файл `Release/SimplePlanetEditor-0.3.zip` в поле для файлов внизу.
7. **НЕ ставь** галочку «Set as a pre-release»: CKAN пропускает пре-релизы.
8. **Publish release**.

## Шаг 3. Заявка в CKAN
1. Открой `https://github.com/KSP-CKAN/NetKAN`.
2. Зайди в папку **NetKAN** → **Add file → Create new file**.
3. Имя файла: `SimplePlanetEditor.netkan`.
4. Открой у себя `SimplePlanetEditor.netkan` в Блокноте, скопируй всё и вставь.
5. Внизу **Propose new file** → **Create pull request** (GitHub сам сделает копию репозитория).
6. Жди: команда CKAN проверит заявку. Если что-то спросят в комментариях, покажи мне.

## Новые версии потом
1. Меняем код → `build.bat`.
2. В `GameData/SimplePlanetEditor/SimplePlanetEditor.version` меняем `VERSION`.
3. Делаем новый zip и новый релиз на GitHub (тег `v0.4` и т.д.).
4. CKAN сам найдёт новую версию за несколько часов, заново подавать заявку не нужно.
