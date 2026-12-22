import { ChangeDetectionStrategy, Component } from '@angular/core';
import { PagePlaceholder } from '@fillin/shared';

// Skeleton only: the real screen comes in its own step.
@Component({
  selector: 'fi-profile-page',
  imports: [PagePlaceholder],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<fi-page-placeholder
    heading="Tu perfil"
    description="Tus datos y la seguridad de tu cuenta."
    icon="user"
  />`,
})
export class ProfilePage {}
