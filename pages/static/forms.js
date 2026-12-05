const form = document.querySelector(".mockup-form");
const status = form.querySelector(".form-status");
const fileInput = form.querySelector('input[type="file"]');
const preview = document.querySelector(".admin-preview img");

form.addEventListener("submit", async (event) => {
  event.preventDefault();
  const button = form.querySelector('button[type="submit"]');
  const fields = Object.fromEntries(new FormData(form));
  button.disabled = true;
  status.textContent = "";
  try {
    if (fileInput) {
      const file = fileInput.files[0];
      if (file.size > 2 * 1024 * 1024) {
        status.textContent = "Изображение должно быть не больше 2 МБ.";
        return;
      }
      fields.image = await new Promise((resolve, reject) => {
        const reader = new FileReader();
        reader.onload = () => resolve(reader.result);
        reader.onerror = () => reject(reader.error);
        reader.readAsDataURL(file);
      });
    }

    const response = await fetch(form.action, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(fields)
    });
    const result = await response.json();
    status.textContent = result.message;
    if (response.ok && result.redirect) window.location.assign(result.redirect);
  } catch {
    status.textContent = "Не удалось отправить форму. Попробуйте ещё раз.";
  } finally {
    button.disabled = false;
  }
});


if (fileInput && preview) {
  const original = preview.src;
  let previewUrl;
  fileInput.addEventListener("change", () => {
    if (previewUrl) URL.revokeObjectURL(previewUrl);
    const file = fileInput.files[0];
    previewUrl = file ? URL.createObjectURL(file) : undefined;
    preview.src = previewUrl ?? original;
    status.textContent = file ? file.name : "";
  });
}

