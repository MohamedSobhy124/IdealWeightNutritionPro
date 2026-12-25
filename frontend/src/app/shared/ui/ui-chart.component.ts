import { isPlatformBrowser } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, PLATFORM_ID } from '@angular/core';
import { ChartConfiguration, ChartData, ChartOptions, ChartType } from 'chart.js';
import { BaseChartDirective } from 'ng2-charts';
import { ThemeService } from '../../core/services/theme.service';

@Component({
  selector: 'ui-chart',
  standalone: true,
  imports: [BaseChartDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="relative" [style.height]="height()">
      @if (isBrowser) {
        <canvas
          baseChart
          [type]="type()"
          [data]="data()"
          [options]="mergedOptions()"
        ></canvas>
      } @else {
        <div class="ui-skeleton h-full w-full"></div>
      }
    </div>
  `,
})
export class UiChartComponent {
  private readonly platformId = inject(PLATFORM_ID);
  private readonly theme = inject(ThemeService);
  protected readonly isBrowser = isPlatformBrowser(this.platformId);

  readonly type = input<ChartType>('line');
  readonly data = input.required<ChartData>();
  readonly options = input<ChartConfiguration['options']>({});
  readonly height = input('300px');

  protected readonly mergedOptions = computed<ChartConfiguration['options']>(() => {
    const options = this.options();
    const dark = this.theme.isDark();
    // Chart.js needs plain colours, not CSS variables.
    const text = dark ? '#CCD6D0' : '#4A5852';
    const line = dark ? 'rgb(255 255 255 / 0.12)' : 'rgb(0 0 0 / 0.08)';
    return {
      responsive: true,
      maintainAspectRatio: false,
      color: text,
      ...options,
      scales: Object.fromEntries(
        Object.entries(options?.scales ?? {}).map(([axis, scale]) => [
          axis,
          { ...scale, ticks: { color: text, ...scale?.ticks }, grid: { color: line, ...scale?.grid } },
        ]),
      ) as ChartOptions['scales'],
      plugins: {
        ...options?.plugins,
        legend: {
          labels: { usePointStyle: true, boxWidth: 8, font: { family: 'Manrope' } },
          ...options?.plugins?.legend,
        },
      },
    };
  });
}
