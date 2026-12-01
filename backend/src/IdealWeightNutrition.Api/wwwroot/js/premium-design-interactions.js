/* ===================================
   PREMIUM DESIGN INTERACTIONS
   JavaScript for Cool Design Features
   =================================== */

(function() {
    'use strict';

    // ===================================
    // 1. CUSTOM CURSOR EFFECT
    // ===================================
    function initCustomCursor() {
        if (window.matchMedia('(pointer: fine)').matches) {
            const cursor = document.createElement('div');
            const cursorDot = document.createElement('div');
            cursor.className = 'custom-cursor';
            cursorDot.className = 'custom-cursor-dot';
            document.body.appendChild(cursor);
            document.body.appendChild(cursorDot);

            let mouseX = 0, mouseY = 0;
            let cursorX = 0, cursorY = 0;
            let dotX = 0, dotY = 0;

            document.addEventListener('mousemove', (e) => {
                mouseX = e.clientX;
                mouseY = e.clientY;
            });

            // Smooth cursor animation
            function animateCursor() {
                cursorX += (mouseX - cursorX) * 0.1;
                cursorY += (mouseY - cursorY) * 0.1;
                cursor.style.left = cursorX + 'px';
                cursor.style.top = cursorY + 'px';

                dotX += (mouseX - dotX) * 0.3;
                dotY += (mouseY - dotY) * 0.3;
                cursorDot.style.left = dotX + 'px';
                cursorDot.style.top = dotY + 'px';

                requestAnimationFrame(animateCursor);
            }
            animateCursor();

            // Hover effects
            const hoverElements = document.querySelectorAll('a, button, .product-card, .nav-link');
            hoverElements.forEach(el => {
                el.addEventListener('mouseenter', () => cursor.classList.add('hover'));
                el.addEventListener('mouseleave', () => cursor.classList.remove('hover'));
            });
        }
    }

    // ===================================
    // 2. SCROLL PROGRESS INDICATOR
    // ===================================
    function initScrollProgress() {
        const progressBar = document.createElement('div');
        progressBar.className = 'scroll-progress';
        document.body.appendChild(progressBar);

        window.addEventListener('scroll', () => {
            const windowHeight = document.documentElement.scrollHeight - window.innerHeight;
            const scrolled = (window.scrollY / windowHeight) * 100;
            progressBar.style.width = scrolled + '%';
        });
    }

    // ===================================
    // 3. PARALLAX SCROLLING
    // ===================================
    function initParallax() {
        const parallaxElements = document.querySelectorAll('.parallax-element');
        
        window.addEventListener('scroll', () => {
            const scrolled = window.pageYOffset;
            
            parallaxElements.forEach((element, index) => {
                const speed = 0.5 + (index * 0.1);
                const yPos = -(scrolled * speed);
                element.style.transform = `translateY(${yPos}px)`;
            });
        });
    }

    // ===================================
    // 4. PARTICLE BACKGROUND
    // ===================================
    function initParticleBackground() {
        const container = document.createElement('div');
        container.className = 'particle-background';
        document.body.appendChild(container);

        for (let i = 0; i < 20; i++) {
            const particle = document.createElement('div');
            particle.className = 'particle';
            particle.style.left = Math.random() * 100 + '%';
            particle.style.top = Math.random() * 100 + '%';
            particle.style.animationDelay = Math.random() * 20 + 's';
            particle.style.animationDuration = (15 + Math.random() * 10) + 's';
            container.appendChild(particle);
        }
    }

    // ===================================
    // 5. SMOOTH PAGE TRANSITIONS
    // ===================================
    function initPageTransitions() {
        const transition = document.createElement('div');
        transition.className = 'page-transition';
        document.body.appendChild(transition);

        document.querySelectorAll('a[href^="/"]').forEach(link => {
            link.addEventListener('click', (e) => {
                const href = link.getAttribute('href');
                if (href && !href.startsWith('#') && !link.hasAttribute('target')) {
                    e.preventDefault();
                    transition.classList.add('active');
                    
                    setTimeout(() => {
                        window.location.href = href;
                    }, 300);
                }
            });
        });
    }

    // ===================================
    // 6. 3D CARD TILT EFFECT
    // ===================================
    function init3DCardTilt() {
        const cards = document.querySelectorAll('.product-card-3d');
        
        cards.forEach(card => {
            card.addEventListener('mousemove', (e) => {
                const rect = card.getBoundingClientRect();
                const x = e.clientX - rect.left;
                const y = e.clientY - rect.top;
                
                const centerX = rect.width / 2;
                const centerY = rect.height / 2;
                
                const rotateX = (y - centerY) / 10;
                const rotateY = (centerX - x) / 10;
                
                card.style.transform = `perspective(1000px) rotateX(${rotateX}deg) rotateY(${rotateY}deg) translateY(-10px)`;
            });
            
            card.addEventListener('mouseleave', () => {
                card.style.transform = 'perspective(1000px) rotateX(0) rotateY(0) translateY(0)';
            });
        });
    }

    // ===================================
    // 7. INTERSECTION OBSERVER ANIMATIONS
    // ===================================
    function initScrollAnimations() {
        const observerOptions = {
            threshold: 0.1,
            rootMargin: '0px 0px -50px 0px'
        };

        const observer = new IntersectionObserver((entries) => {
            entries.forEach(entry => {
                if (entry.isIntersecting) {
                    entry.target.style.opacity = '1';
                    entry.target.style.transform = 'translateY(0)';
                    observer.unobserve(entry.target);
                }
            });
        }, observerOptions);

        document.querySelectorAll('.fade-in-on-scroll').forEach(el => {
            el.style.opacity = '0';
            el.style.transform = 'translateY(30px)';
            el.style.transition = 'opacity 0.6s ease, transform 0.6s ease';
            observer.observe(el);
        });
    }

    // ===================================
    // 8. MORPHING SHAPES
    // ===================================
    function initMorphingShapes() {
        const container = document.querySelector('.hero-section');
        if (container) {
            for (let i = 0; i < 2; i++) {
                const shape = document.createElement('div');
                shape.className = 'morphing-shape';
                container.appendChild(shape);
            }
        }
    }

    // ===================================
    // 9. TEXT REVEAL ANIMATION
    // ===================================
    function initTextReveal() {
        const textElements = document.querySelectorAll('.text-reveal');
        
        textElements.forEach(el => {
            const text = el.textContent;
            el.innerHTML = '';
            
            text.split('').forEach((char, index) => {
                const span = document.createElement('span');
                span.textContent = char === ' ' ? '\u00A0' : char;
                span.style.opacity = '0';
                span.style.animation = `fadeInChar 0.5s ease forwards ${index * 0.05}s`;
                el.appendChild(span);
            });
        });
    }

    // ===================================
    // 10. INITIALIZE ALL FEATURES
    // ===================================
    function init() {
        if (document.readyState === 'loading') {
            document.addEventListener('DOMContentLoaded', init);
            return;
        }

        // Initialize features
        initCustomCursor();
        initScrollProgress();
        initParallax();
        //initParticleBackground();
        init3DCardTilt();
        initScrollAnimations();
        initMorphingShapes();
        initTextReveal();
        
        // Page transitions only on non-mobile
        if (window.innerWidth > 768) {
            initPageTransitions();
        }
    }

    // Add CSS for text reveal animation
    const style = document.createElement('style');
    style.textContent = `
        @keyframes fadeInChar {
            from {
                opacity: 0;
                transform: translateY(20px);
            }
            to {
                opacity: 1;
                transform: translateY(0);
            }
        }
    `;
    document.head.appendChild(style);

    // Start initialization
    init();
})();
