/* STC89C516RD+ family, Prechin-7. Nominal 11.0592 MHz, 12T.
 * UART RX only on P3.0, timer 1 mode 2, 9600 8N1.
 * Timer 0 mode 2: 230 machine cycles / tick, 20 ticks per PWM period.
 * No ISP writes. No direction until explicit arm AND a valid motion frame. */
#include "car.h"
#ifndef CAR_HOST_TEST
#include <REG52.H>
#define TIMER_ISR interrupt 1 using 1
#define UART_ISR  interrupt 4 using 2
#else
#define TIMER_ISR
#define UART_ISR
static volatile u8 P1, EA, RI, TI, SBUF;
#endif

#define FIFO_MASK 15
static volatile u8 fifo[16], wr, rd, fault, ticks, phase;
static volatile u8 active_mask, active_high;

void timer0_isr(void) TIMER_ISR
{
    if (++phase >= CAR_PWM_STEPS) {
        phase = 0;
        if (ticks >= 2) fault = 1;
        else ++ticks;
    }
    if (fault || phase >= active_high) P1 = 0;
    else P1 = active_mask;
}

void uart_isr(void) UART_ISR
{
    u8 next, octet;
    if (RI) {
        octet = SBUF; RI = 0;
        next = (u8)((wr + 1) & FIFO_MASK);
        if (next == rd) { fault = 1; P1 = 0; }
        else { fifo[wr] = octet; wr = next; }
    }
    if (TI) TI = 0;
}

static void reset_controller(void)
{
    P1 = 0;
    wr = rd = phase = ticks = fault = 0;
    active_mask = active_high = 0;
    car_init();
}

static void foreground(void)
{
    u8 octet, due;
    if (fault) {
        EA = 0;
        active_high = active_mask = P1 = 0;
        rd = wr; ticks = 0; fault = 0;
        EA = 1;
        car_stop();
        return;
    }
    EA = 0;
    due = ticks;
    if (due) --ticks;
    EA = 1;
    if (due) car_tick();
    if (rd != wr) {
        octet = fifo[rd]; rd = (u8)((rd + 1) & FIFO_MASK);
        car_rx(octet);
    } else if (!due) return;
    EA = 0;
    if (!car_high || fault) {
        active_high = active_mask = P1 = 0;
    } else {
        active_mask = car_mask;
        active_high = car_high;
    }
    EA = 1;
}

#ifndef CAR_HOST_TEST
void main(void)
{
    EA = 0; P1 = 0;
    reset_controller();
    P3 |= 0x03;
    SCON = 0x50;
    PCON &= 0x7F;
    TMOD = 0x22;
    TH1 = 0xFD; TL1 = 0xFD;
    TH0 = 26; TL0 = 26;
    TF0 = 0; TF1 = 0;
    PT0 = 1; ET0 = 1; ET1 = 0; ES = 1;
    TR1 = 1; TR0 = 1; EA = 1;
    while (1) foreground();
}
#endif
