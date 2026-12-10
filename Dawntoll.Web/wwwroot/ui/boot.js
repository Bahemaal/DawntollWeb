async function openDawntoll() {
  try {
    await Blazor.start();
  } catch {
    document.querySelector('.boot .rail-loading')?.remove();
    document.getElementById('blazor-error-ui').style.display='block';
  }
}

openDawntoll();
