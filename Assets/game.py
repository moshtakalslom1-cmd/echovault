import random
import sys
import pygame

WIDTH, HEIGHT = 800, 600
FPS = 60

BG_COLOR = (18, 20, 28)
PLAYER_COLOR = (56, 189, 248)
OBSTACLE_COLOR = (239, 68, 68)
TEXT_COLOR = (241, 245, 249)

PLAYER_SIZE = 42
PLAYER_SPEED = 7
OBSTACLE_WIDTH = 46
OBSTACLE_HEIGHT = 28
BASE_SPEED = 4.5
SPAWN_INTERVAL_MS = 650


class Game:
    def __init__(self):
        pygame.init()
        pygame.display.set_caption("2D Survival Game")
        self.screen = pygame.display.set_mode((WIDTH, HEIGHT))
        self.clock = pygame.time.Clock()
        self.font_large = pygame.font.SysFont("arial", 48, bold=True)
        self.font_med = pygame.font.SysFont("arial", 26)
        self.reset()

    def reset(self):
        self.player = pygame.Rect(
            (WIDTH - PLAYER_SIZE) // 2,
            HEIGHT - PLAYER_SIZE - 24,
            PLAYER_SIZE,
            PLAYER_SIZE,
        )
        self.obstacles = []
        self.score = 0
        self.speed = BASE_SPEED
        self.last_spawn = pygame.time.get_ticks()
        self.state = "MENU"

    def spawn_obstacle(self):
        x = random.randint(0, WIDTH - OBSTACLE_WIDTH)
        rect = pygame.Rect(x, -OBSTACLE_HEIGHT, OBSTACLE_WIDTH, OBSTACLE_HEIGHT)
        self.obstacles.append(rect)

    def handle_events(self):
        for event in pygame.event.get():
            if event.type == pygame.QUIT:
                pygame.quit()
                sys.exit()

            if event.type == pygame.KEYDOWN:
                if self.state == "MENU" and event.key in (
                    pygame.K_SPACE,
                    pygame.K_RETURN,
                ):
                    self.state = "PLAYING"
                    self.last_spawn = pygame.time.get_ticks()
                elif self.state == "GAMEOVER" and event.key in (
                    pygame.K_r,
                    pygame.K_SPACE,
                    pygame.K_RETURN,
                ):
                    self.reset()
                    self.state = "PLAYING"

            if event.type == pygame.MOUSEBUTTONDOWN and event.button == 1:
                if self.state == "MENU":
                    self.state = "PLAYING"
                    self.last_spawn = pygame.time.get_ticks()
                elif self.state == "GAMEOVER":
                    self.reset()
                    self.state = "PLAYING"

    def update(self):
        if self.state != "PLAYING":
            return

        keys = pygame.key.get_pressed()
        if keys[pygame.K_LEFT] or keys[pygame.K_a]:
            self.player.x -= PLAYER_SPEED
        if keys[pygame.K_RIGHT] or keys[pygame.K_d]:
            self.player.x += PLAYER_SPEED

        self.player.x = max(0, min(WIDTH - self.player.width, self.player.x))

        now = pygame.time.get_ticks()
        spawn_delay = max(240, SPAWN_INTERVAL_MS - int(self.score * 1.5))
        if now - self.last_spawn >= spawn_delay:
            self.spawn_obstacle()
            self.last_spawn = now

        for obs in self.obstacles[:]:
            obs.y += self.speed
            if obs.colliderect(self.player):
                self.state = "GAMEOVER"
                break
            if obs.top > HEIGHT:
                self.obstacles.remove(obs)
                self.score += 1

        self.speed = BASE_SPEED + min(8.0, self.score * 0.08)

    def draw_centered(self, text, font, y_offset=0):
        surf = font.render(text, True, TEXT_COLOR)
        rect = surf.get_rect(center=(WIDTH // 2, HEIGHT // 2 + y_offset))
        self.screen.blit(surf, rect)

    def draw(self):
        self.screen.fill(BG_COLOR)

        pygame.draw.rect(self.screen, PLAYER_COLOR, self.player, border_radius=6)
        for obs in self.obstacles:
            pygame.draw.rect(
                self.screen, OBSTACLE_COLOR, obs, border_radius=4
            )

        score_surf = self.font_med.render(
            f"Score: {self.score}", True, TEXT_COLOR
        )
        self.screen.blit(score_surf, (16, 14))

        if self.state == "MENU":
            self.draw_centered("2D SURVIVAL", self.font_large, -50)
            self.draw_centered(
                "Move: A/D or Left/Right Arrows", self.font_med, 10
            )
            self.draw_centered(
                "Press SPACE or Click to Start", self.font_med, 55
            )
        elif self.state == "GAMEOVER":
            self.draw_centered("GAME OVER", self.font_large, -50)
            self.draw_centered(f"Final Score: {self.score}", self.font_med, 10)
            self.draw_centered(
                "Press R / SPACE or Click to Restart", self.font_med, 55
            )

        pygame.display.flip()

    def run(self):
        while True:
            self.handle_events()
            self.update()
            self.draw()
            self.clock.tick(FPS)


if __name__ == "__main__":
    Game().run()