(function () {
  function ensureLightbox() {
    var existing = document.querySelector(".image-lightbox");
    if (existing) {
      return existing;
    }

    var overlay = document.createElement("div");
    overlay.className = "image-lightbox";
    overlay.setAttribute("role", "dialog");
    overlay.setAttribute("aria-modal", "true");
    overlay.setAttribute("aria-label", "Screenshot preview");

    var close = document.createElement("button");
    close.className = "image-lightbox__close";
    close.type = "button";
    close.setAttribute("aria-label", "Close screenshot preview");

    var image = document.createElement("img");
    image.alt = "";

    overlay.appendChild(close);
    overlay.appendChild(image);
    document.body.appendChild(overlay);

    function closeLightbox() {
      overlay.classList.remove("is-open");
      image.removeAttribute("src");
      document.body.style.overflow = "";
    }

    overlay.addEventListener("click", function (event) {
      if (event.target === overlay || event.target === image || event.target === close) {
        closeLightbox();
      }
    });

    document.addEventListener("keydown", function (event) {
      if (event.key === "Escape" && overlay.classList.contains("is-open")) {
        closeLightbox();
      }
    });

    return overlay;
  }

  function openLightbox(source) {
    if (!source || source.offsetParent === null) {
      return;
    }

    var overlay = ensureLightbox();
    var image = overlay.querySelector("img");
    image.src = source.currentSrc || source.src;
    image.alt = source.alt || "Screenshot preview";
    overlay.classList.add("is-open");
    document.body.style.overflow = "hidden";
  }

  document.addEventListener("click", function (event) {
    var image = event.target.closest && event.target.closest("img.theme-shot");
    if (!image) {
      return;
    }

    event.preventDefault();
    openLightbox(image);
  });
})();
