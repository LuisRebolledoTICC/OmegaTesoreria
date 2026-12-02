const MODAL_OVERLAY_SELECTOR = '.fixed.inset-0.z-50, .fixed.inset-0.z-\\[60\\], .fixed.inset-0.z-\\[70\\]';
const FOCUSABLE_SELECTOR = [
  'a[href]',
  'button:not([disabled])',
  'input:not([disabled]):not([type="hidden"])',
  'select:not([disabled])',
  'textarea:not([disabled])',
  '[tabindex]:not([tabindex="-1"])',
].join(', ');

function getZIndexWeight(el: HTMLElement): number {
  const z = window.getComputedStyle(el).zIndex;
  const num = Number.parseInt(z, 10);
  return Number.isNaN(num) ? 50 : num;
}

function getVisibleFocusables(container: HTMLElement): HTMLElement[] {
  return Array.from(container.querySelectorAll<HTMLElement>(FOCUSABLE_SELECTOR)).filter((el) => {
    if (el.hasAttribute('disabled') || el.getAttribute('aria-hidden') === 'true') return false;
    const style = window.getComputedStyle(el);
    if (style.display === 'none' || style.visibility === 'hidden') return false;
    return el.offsetParent !== null || style.position === 'fixed';
  });
}

function clearAllInert(): void {
  document.querySelectorAll<HTMLElement>('[data-omega-inert="true"]').forEach((el) => {
    el.removeAttribute('data-omega-inert');
    el.removeAttribute('inert');
    if (el.getAttribute('data-omega-prev-aria-hidden') !== null) {
      const prev = el.getAttribute('data-omega-prev-aria-hidden');
      if (prev) el.setAttribute('aria-hidden', prev);
      else el.removeAttribute('aria-hidden');
      el.removeAttribute('data-omega-prev-aria-hidden');
    } else {
      el.removeAttribute('aria-hidden');
    }
  });
}

function applyInertOutsideModal(modal: HTMLElement): void {
  clearAllInert();
  let current: HTMLElement | null = modal;
  while (current && current !== document.body) {
    const parent = current.parentElement;
    if (!parent) break;
    Array.from(parent.children).forEach((sibling) => {
      if (sibling === current || !(sibling instanceof HTMLElement)) return;
      if (sibling.tagName === 'SCRIPT' || sibling.tagName === 'STYLE') return;
      if (!sibling.hasAttribute('data-omega-inert')) {
        const prevAria = sibling.getAttribute('aria-hidden');
        if (prevAria !== null) {
          sibling.setAttribute('data-omega-prev-aria-hidden', prevAria);
        }
        sibling.setAttribute('data-omega-inert', 'true');
        sibling.setAttribute('inert', '');
        sibling.setAttribute('aria-hidden', 'true');
      }
    });
    current = parent;
  }
}

function hasCriticalOperationInProgress(modal: HTMLElement): boolean {
  const disabledButtons = Array.from(modal.querySelectorAll<HTMLButtonElement>('button[disabled]'));
  return disabledButtons.some((btn) => {
    if (btn.type === 'submit') return true;
    const txt = (btn.textContent || '').toLowerCase();
    return /guardando|registrando|procesando|eliminando|sincronizando|subiendo|relacionando|cerrando|cargando/.test(txt);
  });
}

function findCloseButton(modal: HTMLElement): HTMLButtonElement | null {
  const buttons = Array.from(modal.querySelectorAll<HTMLButtonElement>('button:not([disabled])'));
  const byAria = buttons.find((b) => /cerrar|cancelar/i.test(b.getAttribute('aria-label') || ''));
  if (byAria) return byAria;
  const byText = buttons.find((b) => /^(cancelar|cerrar)$/i.test((b.textContent || '').trim()));
  if (byText) return byText;
  // Botón de X en cabecera (tipo button sin texto)
  return buttons.find((b) => b.type === 'button' && (b.textContent || '').trim() === '' && b.querySelector('svg') !== null) || null;
}

/**
 * Administra de forma centralizada todos los modales de la aplicación:
 * - Bloquea interacción y navegación por teclado (Tab / Shift+Tab) hacia el fondo usando inert + focus trap.
 * - Aplica role="dialog" y aria-modal="true".
 * - Permite cerrar con Escape solo cuando no hay una operación crítica en curso.
 * - Devuelve el foco al elemento que abrió el modal al cerrarlo.
 */
export function initGlobalModalAccessibility(isSidebarOpen: () => boolean): () => void {
  const modalOpeners = new Map<HTMLElement, HTMLElement>();
  let activeModal: HTMLElement | null = null;

  const syncModals = () => {
    const modals = Array.from(document.querySelectorAll<HTMLElement>(MODAL_OVERLAY_SELECTOR))
      .sort((a, b) => getZIndexWeight(a) - getZIndexWeight(b));

    // Limpiar modales cerrados y devolver foco si corresponde
    for (const [modal, opener] of Array.from(modalOpeners.entries())) {
      if (!modal.isConnected) {
        modalOpeners.delete(modal);
        if (modals.length === 0 && opener.isConnected) {
          requestAnimationFrame(() => {
            try {
              opener.focus({ preventScroll: true });
            } catch { /* ignore */ }
          });
        }
      }
    }

    const topModal = modals[modals.length - 1] || null;
    document.body.classList.toggle('omega-modal-open', topModal !== null || isSidebarOpen());

    if (!topModal) {
      activeModal = null;
      if (!isSidebarOpen()) {
        clearAllInert();
      }
      return;
    }

    // Registrar elemento que abrió el modal
    if (!modalOpeners.has(topModal)) {
      const prevFocused = document.activeElement instanceof HTMLElement ? document.activeElement : null;
      if (prevFocused && !topModal.contains(prevFocused)) {
        modalOpeners.set(topModal, prevFocused);
      }
    }

    topModal.setAttribute('role', 'dialog');
    topModal.setAttribute('aria-modal', 'true');
    if (!topModal.hasAttribute('tabindex')) {
      topModal.setAttribute('tabindex', '-1');
    }

    applyInertOutsideModal(topModal);

    if (activeModal !== topModal) {
      activeModal = topModal;
      requestAnimationFrame(() => {
        if (!topModal.isConnected) return;
        const currentFocus = document.activeElement;
        if (!currentFocus || !topModal.contains(currentFocus)) {
          const focusables = getVisibleFocusables(topModal);
          const preferred = focusables.find((el) => el.tagName === 'INPUT' || el.tagName === 'SELECT' || el.tagName === 'TEXTAREA') || focusables[0] || topModal;
          try {
            preferred.focus({ preventScroll: true });
          } catch { /* ignore */ }
        }
      });
    }
  };

  const handleKeyDown = (e: KeyboardEvent) => {
    if (!activeModal || !activeModal.isConnected) return;

    if (e.key === 'Tab') {
      const focusables = getVisibleFocusables(activeModal);
      if (focusables.length === 0) {
        e.preventDefault();
        activeModal.focus();
        return;
      }

      const first = focusables[0];
      const last = focusables[focusables.length - 1];
      const current = document.activeElement as HTMLElement | null;

      if (e.shiftKey) {
        if (!current || !activeModal.contains(current) || current === first) {
          e.preventDefault();
          last.focus();
        }
      } else {
        if (!current || !activeModal.contains(current) || current === last) {
          e.preventDefault();
          first.focus();
        }
      }
      return;
    }

    if (e.key === 'Escape') {
      if (hasCriticalOperationInProgress(activeModal)) return;
      const closeBtn = findCloseButton(activeModal);
      if (closeBtn) {
        e.preventDefault();
        e.stopPropagation();
        closeBtn.click();
      }
    }
  };

  syncModals();
  const observer = new MutationObserver(syncModals);
  observer.observe(document.body, { childList: true, subtree: true });
  document.addEventListener('keydown', handleKeyDown, true);

  return () => {
    observer.disconnect();
    document.removeEventListener('keydown', handleKeyDown, true);
    clearAllInert();
  };
}
