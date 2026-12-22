import { ChangeDetectionStrategy, Component, ElementRef, input, signal, viewChild } from '@angular/core';
import { Icon, MediaUrlPipe } from '@fillin/shared';

/**
 * A court's photos at the top of the turn detail: swipe (scroll-snap) on touch, arrows on desktop, dots for where you
 * are. Shows nothing when the club hasn't uploaded photos.
 */
@Component({
  selector: 'fi-court-gallery',
  imports: [Icon, MediaUrlPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (images().length > 0) {
      <div
        #track
        class="track"
        tabindex="0"
        role="region"
        [attr.aria-label]="'Fotos de ' + courtName() + (images().length > 1 ? ': deslizá o usá las flechas' : '')"
        (scroll)="onScroll()"
        (keydown.arrowright)="go(1, $event)"
        (keydown.arrowleft)="go(-1, $event)"
      >
        @for (url of images(); track url; let i = $index) {
          <img
            class="photo"
            [src]="url | fiMedia"
            [alt]="'Foto ' + (i + 1) + ' de ' + images().length + ' de ' + courtName()"
            [attr.loading]="i === 0 ? 'eager' : 'lazy'"
            draggable="false"
          />
        }
      </div>
      @if (images().length > 1) {
        <button type="button" class="nav prev" aria-label="Foto anterior" [disabled]="current() === 0" (click)="go(-1)">
          <fi-icon name="chevron-left" size="sm" />
        </button>
        <button type="button" class="nav next" aria-label="Foto siguiente" [disabled]="current() === images().length - 1" (click)="go(1)">
          <fi-icon name="chevron-right" size="sm" />
        </button>
        <span class="dots" aria-hidden="true">
          @for (url of images(); track url; let i = $index) {
            <span class="dot" [class.is-current]="i === current()"></span>
          }
        </span>
      }
    }
  `,
  styles: `
    :host { position: relative; display: block; }
    :host:empty { display: none; }
    .track {
      display: grid;
      grid-auto-columns: 100%;
      grid-auto-flow: column;
      aspect-ratio: 16 / 10;
      overflow-x: auto;
      scroll-snap-type: x mandatory;
      scroll-behavior: smooth;
      scrollbar-width: none;
      border-radius: var(--radius-md);
      background: var(--color-surface-sunken);
      overscroll-behavior-x: contain;
    }
    .track::-webkit-scrollbar { display: none; }
    .track:focus-visible { outline: 2px solid var(--color-focus-ring); outline-offset: 2px; }
    .photo { width: 100%; height: 100%; object-fit: cover; scroll-snap-align: center; user-select: none; }
    .nav {
      position: absolute;
      top: 50%;
      display: grid;
      place-items: center;
      width: 36px;
      height: 36px;
      padding: 0;
      border: 0;
      border-radius: var(--radius-pill);
      background: var(--color-surface-raised);
      color: var(--color-text);
      box-shadow: var(--shadow-sm);
      transform: translateY(-50%);
      transition: opacity var(--duration-fast) var(--ease-out), transform var(--duration-instant) var(--ease-out);
    }
    .nav:disabled { opacity: 0; pointer-events: none; }
    .nav:active { transform: translateY(-50%) scale(0.94); }
    .prev { left: var(--space-2); }
    .next { right: var(--space-2); }
    .dots {
      position: absolute;
      bottom: var(--space-2);
      left: 50%;
      display: flex;
      gap: 6px;
      padding: 4px 8px;
      border-radius: var(--radius-pill);
      background: var(--color-surface-raised);
      transform: translateX(-50%);
    }
    .dot {
      width: 6px;
      height: 6px;
      border-radius: 50%;
      background: var(--color-border-strong);
      transition: background-color var(--duration-fast) var(--ease-out), transform var(--duration-fast) var(--ease-out);
    }
    .dot.is-current { background: var(--color-primary); transform: scale(1.3); }
    @media (hover: none) { .nav { display: none; } }
    @media (prefers-reduced-motion: reduce) { .track { scroll-behavior: auto; } }
  `,
})
export class CourtGallery {
  readonly images = input.required<readonly string[]>();
  readonly courtName = input.required<string>();

  protected readonly current = signal(0);
  private readonly track = viewChild<ElementRef<HTMLElement>>('track');

  protected onScroll(): void {
    const el = this.track()?.nativeElement;
    if (el) this.current.set(Math.round(el.scrollLeft / el.clientWidth));
  }

  protected go(step: number, event?: Event): void {
    event?.preventDefault();
    const el = this.track()?.nativeElement;
    if (!el) return;
    const next = Math.min(Math.max(this.current() + step, 0), this.images().length - 1);
    el.scrollTo({ left: next * el.clientWidth });
    this.current.set(next);
  }
}
