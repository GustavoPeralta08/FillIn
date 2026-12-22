import { ChangeDetectionStrategy, Component, ElementRef, inject, input, output, signal, type OnInit } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { ApiError, AuthService, ClubsApi, Icon, type ClubResponse } from '@fillin/shared';

type Field = 'name' | 'address' | 'area';

const FIELD_OF: Record<string, Field> = {
  invalid_club_name: 'name',
  invalid_address: 'address',
  invalid_area: 'area',
};

/** Suggestions only: any neighborhood or zone can be typed. */
const AREAS = [
  'Alberdi', 'Alta Córdoba', 'Argüello', 'Barrio Jardín', 'Cerro de las Rosas', 'Centro', 'Cofico',
  'General Paz', 'Güemes', 'Jardín Espinosa', 'Manantiales', 'Nueva Córdoba', 'San Vicente', 'Urca',
  'Valle Escondido', 'Villa Belgrano', 'Villa Cabrera',
];

/**
 * Deposit and cancellation notice are set later in "Mi club"; the sign-up starts with none and the
 * usual 24 h (the API requires both).
 */
const DEFAULT_DEPOSIT = 0;
const DEFAULT_CANCELLATION_HOURS = 24;

/** The club's name, address and area: creates the club (pending) or edits it. */
@Component({
  selector: 'fi-club-step',
  imports: [ReactiveFormsModule, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './club-step.html',
  styleUrl: './onboarding-forms.scss',
})
export class ClubStep implements OnInit {
  private readonly api = inject(ClubsApi);
  private readonly auth = inject(AuthService);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  /** The club when editing it; null to create it. */
  readonly club = input<ClubResponse | null>(null);
  readonly saved = output<ClubResponse>();
  readonly cancelled = output<void>();

  protected readonly areas = AREAS;
  protected readonly submitting = signal(false);
  protected readonly submitted = signal(false);
  protected readonly serverErrors = signal<Partial<Record<Field, string>>>({});
  protected readonly formError = signal<string | null>(null);

  protected readonly form = new FormGroup({
    name: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.minLength(2), Validators.maxLength(120)] }),
    address: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.minLength(5), Validators.maxLength(200)] }),
    area: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.minLength(2), Validators.maxLength(80)] }),
  });

  ngOnInit(): void {
    const club = this.club();
    if (club) this.form.setValue({ name: club.name, address: club.address, area: club.area });
    setTimeout(() => this.host.nativeElement.querySelector<HTMLInputElement>('#club-name')?.focus());
  }

  protected errorFor(field: Field): string | null {
    const server = this.serverErrors()[field];
    if (server) return server;
    const control = this.form.controls[field];
    if (!control.invalid || !(control.touched || this.submitted())) return null;
    const required = control.errors?.['required'];
    switch (field) {
      case 'name':
        return required ? 'Ingresá el nombre del club.' : 'El nombre tiene que tener entre 2 y 120 caracteres.';
      case 'address':
        return required ? 'Ingresá la dirección.' : 'La dirección tiene que tener entre 5 y 200 caracteres.';
      case 'area':
        return required ? 'Ingresá el barrio o la zona.' : 'El barrio tiene que tener entre 2 y 80 caracteres.';
    }
  }

  protected clearServerError(field: Field): void {
    if (this.serverErrors()[field]) this.serverErrors.update(({ [field]: _, ...rest }) => rest);
    this.formError.set(null);
  }

  protected async submit(): Promise<void> {
    if (this.submitting()) return;
    this.submitted.set(true);
    this.formError.set(null);
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.focusFirstError();
      return;
    }

    const { name, address, area } = this.form.getRawValue();
    const current = this.club();
    this.submitting.set(true);
    try {
      const request = {
        name: name.trim(),
        address: address.trim(),
        area: area.trim(),
        depositPercentage: current?.depositPercentage ?? DEFAULT_DEPOSIT,
        cancellationNoticeHours: current?.cancellationNoticeHours ?? DEFAULT_CANCELLATION_HOURS,
      };
      const club = current
        ? await firstValueFrom(this.api.update(current.id, request))
        : await firstValueFrom(this.api.create(request));
      // Creating the club made this user club_admin: the role arrives with fresh tokens.
      if (!current) await this.auth.refresh();
      this.saved.emit(club);
    } catch (error) {
      const apiError = ApiError.from(error);
      const field = FIELD_OF[apiError.code];
      if (field) {
        this.serverErrors.update((errors) => ({ ...errors, [field]: apiError.message }));
        this.focusFirstError();
      } else {
        this.formError.set(apiError.message);
      }
    } finally {
      this.submitting.set(false);
    }
  }

  private focusFirstError(): void {
    setTimeout(() => this.host.nativeElement.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus());
  }
}
