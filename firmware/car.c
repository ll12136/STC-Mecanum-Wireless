#include "car.h"
#include "wheels.h"

u8 car_armed, car_mask, car_duty, car_high;
static u8 goal, direction, lease, last_mask, quiet;
static u8 prev_seq, seq_known, frame[5], used, gap;

u8 car_crc(u8 value, u8 octet)
{
    u8 j;
    value ^= octet;
    for (j = 0; j != 8; ++j) {
        if (value & 0x80) value = (u8)((value << 1) ^ 7);
        else value = (u8)(value << 1);
    }
    return value;
}

static void brake(void)
{
    car_mask = car_duty = car_high = 0;
}

void car_stop(void)
{
    brake();
    car_armed = goal = direction = lease = used = gap = 0;
    /* Don't forget polarity when neutral/stop and re-arm are very close. */
}

void car_init(void)
{
    prev_seq = seq_known = last_mask = 0;
    quiet = CAR_GUARD_TICKS;
    car_stop();
}

/* Standard X-layout viewed from above. Wheels: FL, FR, RL, RR.
 * The bits in each pair select one of the two L9110S inputs. */
static u8 wheel_mask(u8 cmd)
{
    switch (cmd) {
    case 'W': return FL_F | FR_F | RL_F | RR_F;
    case 'S': return FL_R | FR_R | RL_R | RR_R;
    case 'A': return FL_R | FR_F | RL_R | RR_F;
    case 'D': return FL_F | FR_R | RL_F | RR_R;
    case 'Q': return FL_R | FR_F | RL_F | RR_R;
    case 'E': return FL_F | FR_R | RL_R | RR_F;
    default:  return 0;
    }
}

static void accept(void)
{
    u8 seq, cmd, duty, delta, next_mask;
    seq = frame[1]; cmd = frame[2]; duty = frame[3];
    if (cmd == 'X') {
        car_stop(); prev_seq = seq; seq_known = 1;
        return;
    }
    delta = (u8)(seq - prev_seq);
    if (seq_known && (delta == 0 || delta > 127)) return;
    if (cmd == 'M' && !duty) {
        car_stop(); car_armed = 1;
    } else if (!car_armed) {
        return;
    } else if (cmd == 'N' && !duty) {
        brake(); direction = goal = 0;
    } else {
        next_mask = wheel_mask(cmd);
        if (!duty || duty > CAR_MAX_DUTY || !next_mask) {
            car_stop(); return;
        }
        if (direction != next_mask) brake();
        direction = next_mask; goal = duty;
    }
    prev_seq = seq; seq_known = 1;
    lease = CAR_LEASE_TICKS;
}

void car_rx(u8 octet)
{
    u8 i, crc, restart;
    if (!used && octet != 0xA5) return;
    frame[used++] = octet; gap = 0;
    if (used != 5) return;
    crc = 0;
    for (i = 0; i < 4; ++i) crc = car_crc(crc, frame[i]);
    if (crc == frame[4]) {
        used = 0;
        accept();
    } else {
        /* Preserve a possible next marker if bytes were dropped. */
        restart = 1;
        while (restart < 5 && frame[restart] != 0xA5) ++restart;
        used = (u8)(5 - restart);
        for (i = 0; i < used; ++i) frame[i] = frame[i + restart];
    }
}

void car_tick(void)
{
    if (used && ++gap >= 5) used = 0;
    if (!car_mask && quiet < CAR_GUARD_TICKS) ++quiet;
    if (!car_armed) return;
    if (!lease || !--lease) { car_stop(); return; }
    if (!direction || !goal ||
        (direction != last_mask && quiet < CAR_GUARD_TICKS)) {
        brake(); return;
    }
    /* Ramp up by two percentage points per cycle; reducing duty is immediate. */
    if (car_duty + 2 < goal) car_duty += 2;
    else car_duty = goal;
    car_high = (u8)((car_duty + 2) / 5);
    if (car_high) {
        car_mask = last_mask = direction; quiet = 0;
    } else car_mask = 0;
}
