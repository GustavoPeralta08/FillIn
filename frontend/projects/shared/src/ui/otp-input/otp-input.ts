import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  Injector,
  afterNextRender,
  inject,
  computed,
  input,
  model,
  output,
  signal,
  viewChild,
} from '@angular/core';

/**
 * Code input shown as separate boxes. Underneath it is ONE real input, so paste, SMS autofill
 * (autocomplete="one-time-code"), password managers and screen readers work as usual.
 */
@Component({
  selector: 'fi-otp-input',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '[class.is-invalid]': 'invalid()',
    '[class.is-success]': 'success()',
    '[class.is-disabled]': 'disabled()',
  },
  template: `
    <div class="boxes" [class.shake]="shaking()" (animationend)="shaking.set(false)" aria-hidden="true">
      @for (slot of slots(); track $index) {
        <span class="box" [class.filled]="slot.char" [class.active]="slot.active">
          @if (slot.char) {
            <span class="char">{{ slot.char }}</span>
          } @else if (slot.active) {
            <span class="caret"></span>
          }
        </span>
      }
    </div>
    <input
      #field
      class="real"
      type="text"
      inputmode="numeric"
      autocomplete="one-time-code"
      [attr.maxlength]="length()"
      [attr.aria-label]="label()"
      [attr.aria-invalid]="invalid() || null"
      [attr.aria-describedby]="describedBy()"
      [disabled]="disabled()"
      [value]="value()"
      (input)="onInput(field)"
      (focus)="focused.set(true)"
      (blur)="focused.set(false)"
      (select)="field.setSelectionRange(field.value.length, field.value.length)"
    />
  `,
  styleUrl: './otp-input.scss',
})
export class OtpInput {
  readonly length = input(6);
  readonly label = input('Código de verificación');
  readonly describedBy = input<string | null>(null);
  readonly invalid = input(false);
  readonly success = input(false);
  readonly disabled = input(false);
  readonly value = model('');
  /** Emitted with the code when all the digits are in. */
  readonly completed = output<string>();

  protected readonly focused = signal(false);
  protected readonly shaking = signal(false);
  private readonly field = viewChild.required<ElementRef<HTMLInputElement>>('field');
  private readonly injector = inject(Injector);

  protected readonly slots = computed(() => {
    const value = this.value();
    return Array.from({ length: this.length() }, (_, i) => ({
      char: value[i] ?? '',
      active: this.focused() && i === Math.min(value.length, this.length() - 1) && !value[i],
    }));
  });

  /** Focuses after the next render, so it also works right after `disabled` turns false. */
  focus(): void {
    afterNextRender(() => this.field().nativeElement.focus(), { injector: this.injector });
  }

  /** Empties the boxes and focuses them again (after a wrong code). */
  clear(): void {
    this.value.set('');
    this.field().nativeElement.value = '';
    this.focus();
  }

  /** Short horizontal shake: "that code was wrong". */
  shake(): void {
    this.shaking.set(false);
    requestAnimationFrame(() => this.shaking.set(true));
  }

  protected onInput(field: HTMLInputElement): void {
    const digits = field.value.replace(/\D/g, '').slice(0, this.length());
    field.value = digits;
    this.value.set(digits);
    if (digits.length === this.length()) {
      this.completed.emit(digits);
    }
  }
}
