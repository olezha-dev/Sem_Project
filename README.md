## DURAK 

# Презентация: 

# Макет: https://www.figma.com/design/HG7qB7gZyWUDNJkU5cHsLV/%D0%9E%D0%A0%D0%98%D0%A1-%D0%BB%D0%B5%D0%BA%D1%86%D0%B8%D0%B8?node-id=0-1&t=vAFRuxT1T1jZUBJB-1
- В макете предусмотрен прототип.По логике прототипа разработан итоговый продукт. По дизайну макета сверстан. 
- Исходники (UI-kit) хранятся в папке pages\static.
- сверстанные страницы хранятся в папке pages.

# project
- На данном этапе запускается без использования docker
- запускается через файл powershell в папке project
- $pgPassword = Read-Host 'Пароль пользователя postgres' -MaskInput
$escapedPassword = $pgPassword.Replace('"', '""')
$env:POSTGRES_CONNECTION_STRING = 'Host=localhost;Port=5432;Database=project_db;Username=postgres;Password="' + $escapedPassword + '"'
dotnet run
- пароль к базе данных "5432"
- содержит 7 разделов: меню, страница входа, каталог карт, страница рубашки карты и их содержания, а также меню их создания и общие сведения.