import { ChangeDetectionStrategy, Component } from '@angular/core';
import { PagePlaceholder } from '@fillin/shared';

// Skeleton only: the real screen comes in its own step.
@Component({
  selector: 'fi-club-settings-page',
  imports: [PagePlaceholder],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<fi-page-placeholder
    heading="Mi club"
    description="Nombre, dirección y zona del club."
    icon="building"
  />`,
})
export class ClubSettingsPage {}
