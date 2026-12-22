import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  effect,
  input,
  output,
  viewChild,
} from '@angular/core';
import { Icon } from '@fillin/shared';

let nextId = 0;

/**
 * Modal side panel (desktop) / bottom sheet (phones) on the native <dialog>: focus trap, Escape and
 * the backdrop come for free. It slides in and out with CSS (@starting-style + allow-discrete).
 */
@Component({
  selector: 'fi-sheet',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <dialog #dialog class="sheet" [attr.aria-labelledby]="titleId" (close)="closed.emit()" (click)="onClick($event)">
      <div class="sheet-panel">
        <header class="sheet-head">
          <h2 [id]="titleId">{{ heading() }}</h2>
          <button type="button" class="icon-button" aria-label="Cerrar" (click)="dialog.close()">
            <fi-icon name="x" />
          </button>
        </header>
        <div class="sheet-body"><ng-content /></div>
      </div>
    </dialog>
  `,
  styleUrl: './sheet.scss',
})
export class Sheet {
  readonly heading = input.required<string>();
  readonly open = input(false);
  readonly closed = output<void>();

  protected readonly titleId = `sheet-title-${++nextId}`;
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');

  constructor() {
    effect(() => {
      const dialog = this.dialog().nativeElement;
      if (this.open() && !dialog.open) dialog.showModal();
      if (!this.open() && dialog.open) dialog.close();
    });
  }

  /** A click on the backdrop (the dialog itself, outside the panel) closes it. */
  protected onClick(event: MouseEvent): void {
    if (event.target === this.dialog().nativeElement) this.dialog().nativeElement.close();
  }
}
